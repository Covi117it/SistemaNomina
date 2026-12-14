using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using backend.Data;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Microsoft.EntityFrameworkCore;

namespace backend.Services
{
    public class MariaDbBackupService : IMariaDbBackupService
    {
        private readonly AppDbContext _db;
        private readonly IConfiguration _config;
        private readonly ILogger<MariaDbBackupService> _logger;

        public MariaDbBackupService(AppDbContext db, IConfiguration config, ILogger<MariaDbBackupService> logger)
        {
            _db = db;
            _config = config;
            _logger = logger;
        }

        public async Task GenerarYSubirRespaldoAsync(string quincena, int mes, int ano)
        {
            string tempZipPath = string.Empty;
            string tempEncryptedPath = string.Empty;

            try
            {
                _logger.LogInformation("Iniciando respaldo nativo en C# para la quincena {Quincena}/{Mes}/{Ano}...", quincena, mes, ano);

                string backupName = $"Respaldo_Nomina_{quincena}_{mes}_{ano}_{DateTime.Now:yyyyMMdd_HHmmss}";
                tempZipPath = Path.Combine(Path.GetTempPath(), $"{backupName}.zip");

                // Escribe el SQL directamente en streaming dentro del ZIP (sin archivo .sql plano en disco ni StringBuilder gigante)
                using (var zip = ZipFile.Open(tempZipPath, ZipArchiveMode.Create))
                {
                    var entry = zip.CreateEntry($"{backupName}.sql", CompressionLevel.Optimal);
                    await using var entryStream = entry.Open();
                    await using var writer = new StreamWriter(entryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                    await EscribirScriptSqlNativoAsync(writer);
                    await writer.FlushAsync();
                }

                string? backupKeyStr = Environment.GetEnvironmentVariable("BACKUP_ENCRYPTION_KEY")
                    ?? _config["GoogleDriveBackup:EncryptionKey"];

                if (string.IsNullOrWhiteSpace(backupKeyStr))
                {
                    throw new InvalidOperationException(
                        "Falta la variable 'BACKUP_ENCRYPTION_KEY' (o 'GoogleDriveBackup:EncryptionKey'). Respaldo cancelado por seguridad.");
                }

                tempEncryptedPath = Path.Combine(Path.GetTempPath(), $"{backupName}.zip.enc");
                await CifrarArchivoAsync(tempZipPath, tempEncryptedPath, backupKeyStr);
                
                string clientId = _config["GoogleDriveBackup:ClientId"]!;
                string clientSecret = _config["GoogleDriveBackup:ClientSecret"]!;
                string refreshToken = _config["GoogleDriveBackup:RefreshToken"]!;
                string folderId = _config["GoogleDriveBackup:FolderId"]!;

                var tokenResponse = new TokenResponse { RefreshToken = refreshToken };
                var flowInitializer = new GoogleAuthorizationCodeFlow.Initializer
                {
                    ClientSecrets = new ClientSecrets
                    {
                        ClientId = clientId,
                        ClientSecret = clientSecret
                    },
                    Scopes = new[] { DriveService.ScopeConstants.DriveFile }
                };

                var flow = new GoogleAuthorizationCodeFlow(flowInitializer);
                var credential = new UserCredential(flow, "user", tokenResponse);

                var driveService = new DriveService(new BaseClientService.Initializer()
                {
                    HttpClientInitializer = credential,
                    ApplicationName = "SistemaNominaBackup"
                });

                var fileMetadata = new Google.Apis.Drive.v3.Data.File()
                {
                    Name = $"{backupName}.zip.enc",
                    Parents = new[] { folderId }
                };

                using (var stream = new FileStream(tempEncryptedPath, FileMode.Open, FileAccess.Read))
                {
                    var request = driveService.Files.Create(fileMetadata, stream, "application/octet-stream");
                    request.Fields = "id";
                    var progress = await request.UploadAsync();
                    if (progress.Exception != null)
                    {
                        throw new Exception($"Error al subir archivo a Google Drive: {progress.Exception.Message}", progress.Exception);
                    }
                    _logger.LogInformation("Respaldo nativo cifrado subido a Google Drive con éxito. ID: {FileId}", request.ResponseBody?.Id);
                }

                await AplicarRetencionDriveAsync(driveService, folderId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al generar o subir el respaldo automático nativo a Google Drive.");
            }
            finally
            {
                if (File.Exists(tempZipPath)) File.Delete(tempZipPath);
                if (File.Exists(tempEncryptedPath)) File.Delete(tempEncryptedPath);
            }
        }

        private static async Task CifrarArchivoAsync(string inputFile, string outputFile, string secretKey)
        {
            byte[] key = SHA256.HashData(Encoding.UTF8.GetBytes(secretKey));
            byte[] plainBytes = await File.ReadAllBytesAsync(inputFile);
            byte[] nonce = RandomNumberGenerator.GetBytes(12);
            byte[] cipherBytes = new byte[plainBytes.Length];
            byte[] tag = new byte[16];

            using var aesGcm = new AesGcm(key, 16);
            aesGcm.Encrypt(nonce, plainBytes, cipherBytes, tag);

            // Cabecera explícita "GCM1" (4 bytes) + Nonce (12) + Tag (16) + Ciphertext
            byte[] magic = Encoding.ASCII.GetBytes("GCM1");
            using var outStream = new FileStream(outputFile, FileMode.Create, FileAccess.Write);
            await outStream.WriteAsync(magic);
            await outStream.WriteAsync(nonce);
            await outStream.WriteAsync(tag);
            await outStream.WriteAsync(cipherBytes);
        }

        private async Task EscribirScriptSqlNativoAsync(StreamWriter writer)
        {
            await writer.WriteLineAsync("SET FOREIGN_KEY_CHECKS = 0;");
            await writer.WriteLineAsync();

            await EscribirTablaEnLotesAsync(
                writer,
                "Configuraciones",
                "INSERT INTO `Configuraciones` (`Id`, `SmtpServer`, `SmtpPort`, `SmtpSenderEmail`, `SmtpSenderName`, `SmtpUsername`, `SmtpPassword`, `SmtpEnableSsl`) VALUES",
                _db.Configuraciones.AsNoTracking().OrderBy(c => c.Id).AsAsyncEnumerable(),
                c => $"({c.Id}, {SqlStr(c.SmtpServer)}, {c.SmtpPort}, {SqlStr(c.SmtpSenderEmail)}, {SqlStr(c.SmtpSenderName)}, {SqlStr(c.SmtpUsername)}, {SqlStr(c.SmtpPassword)}, {(c.SmtpEnableSsl ? 1 : 0)})");

            await EscribirTablaEnLotesAsync(
                writer,
                "Empleados",
                "INSERT INTO `Empleados` (`Codigo`, `Nombres`, `TipoDocumento`, `Cedula`, `EStatus`, `Puesto`, `FechaIngreso`, `FechaNacimiento`, `Email`, `FechaCreacion`, `FechaActualizacion`) VALUES",
                _db.Empleados.AsNoTracking().OrderBy(e => e.Codigo).AsAsyncEnumerable(),
                e => $"({SqlStr(e.Codigo)}, {SqlStr(e.Nombres)}, {SqlStr(e.TipoDocumento)}, {SqlStr(e.Cedula)}, {SqlStr(e.EStatus)}, {SqlStr(e.Puesto)}, {SqlDate(e.FechaIngreso)}, {SqlDate(e.FechaNacimiento)}, {SqlStr(e.Email)}, {SqlDate(e.FechaCreacion)}, {SqlDate(e.FechaActualizacion)})");

            await EscribirTablaEnLotesAsync(
                writer,
                "NominaPeriodos",
                "INSERT INTO `NominaPeriodos` (`Id`, `Anio`, `Mes`, `Quincena`, `Concepto`, `FechaProcesado`, `MontoTotalDevengado`, `MontoTotalDeducciones`, `MontoTotalNeto`, `Estado`) VALUES",
                _db.NominaPeriodos.AsNoTracking().OrderBy(p => p.Id).AsAsyncEnumerable(),
                p => $"({p.Id}, {p.Anio}, {p.Mes}, {SqlStr(p.Quincena)}, {SqlStr(p.Concepto)}, {SqlDate(p.FechaProcesado)}, {SqlNum(p.MontoTotalDevengado)}, {SqlNum(p.MontoTotalDeducciones)}, {SqlNum(p.MontoTotalNeto)}, {SqlStr(p.Estado)})");

            await EscribirTablaEnLotesAsync(
                writer,
                "NominaDetalles",
                "INSERT INTO `NominaDetalles` (`Id`, `NominaPeriodoId`, `CodigoEmpleado`, `NombreEmpleadoSnapshot`, `CedulaSnapshot`, `EmailDestinatario`, `SueldoPeriodo`, `Incentivo`, `Reembolso`, `HorasExtras`, `Prestamo`, `CuotaCumpleanos`, `TotalDevengado`, `SeguroVehiculo`, `SeguroMedico`, `Sfs`, `Afp`, `Isr`, `TotalDeducciones`, `NetoPagado`, `CorreoEnviado`, `FechaEnvioCorreo`) VALUES",
                _db.NominaDetalles.AsNoTracking().OrderBy(d => d.Id).AsAsyncEnumerable(),
                d => $"({d.Id}, {d.NominaPeriodoId}, {SqlStr(d.CodigoEmpleado)}, {SqlStr(d.NombreEmpleadoSnapshot)}, {SqlStr(d.CedulaSnapshot)}, {SqlStr(d.EmailDestinatario)}, {SqlNum(d.SueldoPeriodo)}, {SqlNum(d.Incentivo)}, {SqlNum(d.Reembolso)}, {SqlNum(d.HorasExtras)}, {SqlNum(d.Prestamo)}, {SqlNum(d.CuotaCumpleanos)}, {SqlNum(d.TotalDevengado)}, {SqlNum(d.SeguroVehiculo)}, {SqlNum(d.SeguroMedico)}, {SqlNum(d.Sfs)}, {SqlNum(d.Afp)}, {SqlNum(d.Isr)}, {SqlNum(d.TotalDeducciones)}, {SqlNum(d.NetoPagado)}, {(d.CorreoEnviado ? 1 : 0)}, {SqlDate(d.FechaEnvioCorreo)})");

            await EscribirTablaEnLotesAsync(
                writer,
                "EventosRecordatorios",
                "INSERT INTO `EventosRecordatorios` (`Id`, `Titulo`, `Subtitulo`, `FechaHora`, `TipoEvento`, `Prioridad`, `Descripcion`, `AdjuntoNombre`, `TextoAccion`, `FechaCreacion`) VALUES",
                _db.EventosRecordatorios.AsNoTracking().OrderBy(ev => ev.Id).AsAsyncEnumerable(),
                ev => $"({ev.Id}, {SqlStr(ev.Titulo)}, {SqlStr(ev.Subtitulo)}, {SqlDate(ev.FechaHora)}, {SqlStr(ev.TipoEvento)}, {SqlStr(ev.Prioridad)}, {SqlStr(ev.Descripcion)}, {SqlStr(ev.AdjuntoNombre)}, {SqlStr(ev.TextoAccion)}, {SqlDate(ev.FechaCreacion)})");

            await EscribirTablaEnLotesAsync(
                writer,
                "Usuarios",
                "INSERT INTO `Usuarios` (`Id`, `NombreCompleto`, `Email`, `PasswordHash`, `Rol`, `PermisosJson`, `Activo`, `UltimoAcceso`, `FechaCreacion`, `FechaActualizacion`) VALUES",
                _db.Usuarios.AsNoTracking().OrderBy(u => u.Id).AsAsyncEnumerable(),
                u => $"({u.Id}, {SqlStr(u.NombreCompleto)}, {SqlStr(u.Email)}, {SqlStr(u.PasswordHash)}, {SqlStr(u.Rol)}, {SqlStr(u.PermisosJson)}, {(u.Activo ? 1 : 0)}, {SqlDate(u.UltimoAcceso)}, {SqlDate(u.FechaCreacion)}, {SqlDate(u.FechaActualizacion)})");

            await EscribirTablaEnLotesAsync(
                writer,
                "AuditoriasAcciones",
                "INSERT INTO `AuditoriasAcciones` (`Id`, `UsuarioId`, `Modulo`, `Tipo`, `Tarea`, `Detalles`, `FechaHora`, `DireccionIp`, `Dispositivo`) VALUES",
                _db.AuditoriasAcciones.AsNoTracking().OrderBy(a => a.Id).AsAsyncEnumerable(),
                a => $"({a.Id}, {a.UsuarioId}, {SqlStr(a.Modulo)}, {SqlStr(a.Tipo)}, {SqlStr(a.Tarea)}, {SqlStr(a.Detalles)}, {SqlDate(a.FechaHora)}, {SqlStr(a.DireccionIp)}, {SqlStr(a.Dispositivo)})");

            await writer.WriteLineAsync("SET FOREIGN_KEY_CHECKS = 1;");
        }

        private static async Task EscribirTablaEnLotesAsync<T>(
            StreamWriter writer,
            string tabla,
            string insertHeader,
            IAsyncEnumerable<T> filas,
            Func<T, string> formatRow,
            int batchSize = 500)
        {
            await writer.WriteLineAsync($"DELETE FROM `{tabla}`;");
            var batch = new List<string>(batchSize);

            await foreach (var fila in filas)
            {
                batch.Add(formatRow(fila));
                if (batch.Count >= batchSize)
                {
                    await writer.WriteLineAsync(insertHeader);
                    await writer.WriteLineAsync(string.Join(",\n", batch) + ";");
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                await writer.WriteLineAsync(insertHeader);
                await writer.WriteLineAsync(string.Join(",\n", batch) + ";");
            }

            await writer.WriteLineAsync();
        }

        private static string SqlStr(string? value)
        {
            if (value == null) return "NULL";
            return $"'{value.Replace("\\", "\\\\").Replace("'", "''")}'";
        }

        private static string SqlDate(DateTime? value)
        {
            if (value == null) return "NULL";
            return $"'{value.Value:yyyy-MM-dd HH:mm:ss}'";
        }

        private static string SqlNum(decimal value)
        {
            return value.ToString("F2", CultureInfo.InvariantCulture);
        }

        private async Task AplicarRetencionDriveAsync(DriveService driveService, string folderId)
        {
            int maxLimit = int.TryParse(_config["GoogleDriveBackup:MaxRespaldosRetencion"], out int l) ? l : 48;

            var listRequest = driveService.Files.List();
            listRequest.Q = $"'{folderId}' in parents and trashed = false and name contains 'Respaldo_Nomina_'";
            listRequest.Fields = "files(id, name, createdTime)";
            listRequest.OrderBy = "createdTime desc";

            var result = await listRequest.ExecuteAsync();
            var archivos = result.Files;

            if (archivos != null && archivos.Count > maxLimit)
            {
                foreach (var file in archivos.Skip(maxLimit))
                {
                    _logger.LogInformation("Eliminando respaldo antiguo: {Name}", file.Name);
                    await driveService.Files.Delete(file.Id).ExecuteAsync();
                }
            }
        }
    }
}