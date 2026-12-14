using System.Net;
using System.Net.Sockets;
using backend.Common;
using backend.Data;
using backend.DTOs;
using backend.Models;
using backend.Services;
using Microsoft.EntityFrameworkCore;

namespace backend.Endpoints
{
    public static class ConfigEndpoints
    {
        public static void MapConfigEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/config")
                           .WithTags("Configuración del Sistema");

           group.MapGet("/smtp", async (AppDbContext db) =>
            {
                var config = await db.Configuraciones.AsNoTracking().FirstOrDefaultAsync();
                return Results.Ok(new SmtpSettingsResponseDto
                {
                    Server = config?.SmtpServer ?? "smtp.gmail.com",
                    Port = config?.SmtpPort ?? 587,
                    SenderName = config?.SmtpSenderName ?? "Enfoco Nómina",
                    SenderEmail = config?.SmtpSenderEmail ?? "",
                    Username = config?.SmtpUsername ?? "",
                    HasPassword = !string.IsNullOrWhiteSpace(config?.SmtpPassword),
                    EnableSsl = config?.SmtpEnableSsl ?? true
                });
            })
            .RequirePermission(Permissions.UsuariosManage)
            .WithSummary("Obtiene la configuración del servidor SMTP guardada en la base de datos (sin exponer la contraseña).");

            group.MapPost("/smtp", async (SmtpSettings dto, AppDbContext db, ICryptoService cryptoService) =>
            {
                var server = string.IsNullOrWhiteSpace(dto.Server) ? "smtp.gmail.com" : dto.Server.Trim();
                var port = dto.Port > 0 ? dto.Port : 587;

                var (esSeguro, smtpError) = await EsServidorSmtpSeguroAsync(server, port);
                if (!esSeguro)
                {
                    return Results.BadRequest(new { mensaje = smtpError });
                }

                var config = await db.Configuraciones.FirstOrDefaultAsync();
                if (config == null)
                {
                    config = new ConfiguracionSistema();
                    await db.Configuraciones.AddAsync(config);
                }

                config.SmtpServer = server;
                config.SmtpPort = port;
                config.SmtpSenderName = string.IsNullOrWhiteSpace(dto.SenderName) || dto.SenderName.Contains("Institucional")
                    ? "Enfoco Nómina"
                    : dto.SenderName.Trim();
                config.SmtpSenderEmail = dto.SenderEmail?.Trim() ?? "";
                config.SmtpUsername = string.IsNullOrWhiteSpace(dto.Username) ? (dto.SenderEmail?.Trim() ?? "") : dto.Username.Trim();

                // Solo actualizar la contraseña si el usuario envió una nueva; si viene vacía, conservar la actual
                if (!string.IsNullOrWhiteSpace(dto.Password))
                {
                    config.SmtpPassword = cryptoService.Encrypt(dto.Password.Trim());
                }
                config.SmtpEnableSsl = dto.EnableSsl;

                await db.SaveChangesAsync();

                return Results.Ok(new { mensaje = "Configuración SMTP guardada exitosamente en la base de datos de forma cifrada." });
            })
            .RequirePermission(Permissions.UsuariosManage)
            .WithSummary("Guarda o actualiza la configuración del servidor SMTP en la base de datos.");

            group.MapGet("/periodos-disponibles", async (AppDbContext db) =>
            {
                var aniosRegistrados = await db.NominaPeriodos
                    .Where(p => p.Anio > 0)
                    .Select(p => p.Anio)
                    .Distinct()
                    .ToListAsync();

                int currentYear = DateTime.UtcNow.Year;
                if (!aniosRegistrados.Contains(currentYear))
                {
                    aniosRegistrados.Add(currentYear);
                }

                var aniosOrdenados = aniosRegistrados.OrderByDescending(a => a).ToList();

                return Results.Ok(new
                {
                    anios = aniosOrdenados.Select(a => new { label = $"Año {a}", value = a.ToString() }),
                    meses = new[]
                    {
                        new { label = "Todos los Meses", value = "TODOS" },
                        new { label = "Enero", value = "1" },
                        new { label = "Febrero", value = "2" },
                        new { label = "Marzo", value = "3" },
                        new { label = "Abril", value = "4" },
                        new { label = "Mayo", value = "5" },
                        new { label = "Junio", value = "6" },
                        new { label = "Julio", value = "7" },
                        new { label = "Agosto", value = "8" },
                        new { label = "Septiembre", value = "9" },
                        new { label = "Octubre", value = "10" },
                        new { label = "Noviembre", value = "11" },
                        new { label = "Diciembre", value = "12" }
                    },
                    quincenas = new[]
                    {
                        new { label = "Todas las Quincenas", value = "TODAS" },
                        new { label = "1ra Quincena (1Q)", value = "1Q" },
                        new { label = "2da Quincena (2Q)", value = "2Q" }
                    }
                });
            })
            .RequireSession()
            .WithSummary("Obtiene los años, meses y quincenas dinámicos desde la BD.");

            group.MapGet("/catalogos", () =>
            {
                return Results.Ok(new
                {
                    tiposDocumento = new[]
                    {
                        new { label = "1 - Cédula de Identidad", value = "1" },
                        new { label = "2 - Pasaporte", value = "2" }
                    },
                    estatusEmpleado = new[]
                    {
                        new { label = "ACTIVO", value = "ACTIVO" },
                        new { label = "INACTIVO", value = "INACTIVO" }
                    }
                });
            })
            .RequireSession()
            .WithSummary("Devuelve los catálogos estandarizados del sistema.");
        }

                private static readonly HashSet<int> PuertosSmtpPermitidos = new() { 25, 465, 587, 2525 };

        public static async Task<(bool EsSeguro, string? Error)> EsServidorSmtpSeguroAsync(
            string host,
            int port,
            bool resolverDns = true)
        {
            if (!PuertosSmtpPermitidos.Contains(port))
            {
                return (false, "Puerto SMTP no permitido. Usa 25, 465, 587 o 2525.");
            }

            if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "El servidor SMTP no puede apuntar a hosts locales o internos.");
            }

            if (IPAddress.TryParse(host, out var parsedIp))
            {
                if (EsIpPrivadaOReservada(parsedIp))
                {
                    return (false, "No se permiten direcciones IP privadas o reservadas como servidor SMTP.");
                }
                return (true, null);
            }

            if (Uri.CheckHostName(host) != UriHostNameType.Dns)
            {
                return (false, "Nombre de servidor SMTP inválido.");
            }

            if (resolverDns)
            {
                try
                {
                    var ips = await Dns.GetHostAddressesAsync(host);
                    if (ips.Length == 0 || ips.Any(EsIpPrivadaOReservada))
                    {
                        return (false, "El servidor SMTP resuelve a una dirección IP privada o reservada.");
                    }
                }
                catch (SocketException)
                {
                    return (false, "No se pudo resolver el nombre del servidor SMTP.");
                }
            }

            return (true, null);
        }

        private static bool EsIpPrivadaOReservada(IPAddress ip)
        {
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal) return true;
            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                var b = ip.GetAddressBytes();
                return b[0] == 10
                    || b[0] == 127
                    || (b[0] == 169 && b[1] == 254)
                    || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                    || (b[0] == 192 && b[1] == 168)
                    || b[0] == 0;
            }
            return false;
        }
    }

    
}