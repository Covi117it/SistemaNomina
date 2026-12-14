using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using backend.Common;
using backend.Data;
using backend.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace backend.Application.Features.Nomina.Queries
{
    public record PreviewQuincenaQuery(IFormFile File);

    public class PreviewQuincenaQueryHandler
    {
        private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB
        private const long MaxUncompressedZipBytes = 50 * 1024 * 1024; // 50 MB anti zip-bomb
        private const int MaxZipEntries = 500;
        private const int MaxRegistrosNomina = 5000;

        private readonly IExcelService _excelService;
        private readonly AppDbContext _db;

        public PreviewQuincenaQueryHandler(IExcelService excelService, AppDbContext db)
        {
            _excelService = excelService;
            _db = db;
        }

        public async Task<IResult> HandleAsync(PreviewQuincenaQuery query)
        {
            if (query.File == null || query.File.Length == 0)
            {
                return Results.BadRequest(new { mensaje = "Debe proporcionar un archivo Excel de nómina válido." });
            }

            if (query.File.Length > MaxFileSizeBytes)
            {
                return Results.BadRequest(new { mensaje = "El archivo Excel excede el tamaño máximo permitido de 10 MB." });
            }

            var extension = Path.GetExtension(query.File.FileName).ToLowerInvariant();
            if (extension != ".xlsx" && extension != ".xls")
            {
                return Results.BadRequest(new { mensaje = "El archivo debe tener formato .xlsx o .xls." });
            }

            using var memoryStream = new MemoryStream((int)query.File.Length);
            await query.File.CopyToAsync(memoryStream);
            memoryStream.Position = 0;

            if (!ValidarFirmaYSeguridadExcel(memoryStream, extension, out var errorArchivo))
            {
                return Results.BadRequest(new { mensaje = errorArchivo });
            }

            memoryStream.Position = 0;
            var itemsNomina = await _excelService.ProcesarExcelNominaAsync(memoryStream);

            if (itemsNomina.Count == 0)
            {
                return Results.BadRequest(new { mensaje = "No se encontraron registros de nómina válidos en el archivo Excel." });
            }

            if (itemsNomina.Count > MaxRegistrosNomina)
            {
                return Results.BadRequest(new { mensaje = $"El archivo supera el límite máximo permitido de {MaxRegistrosNomina} registros por nómina." });
            }

            var codigosEnExcel = itemsNomina
                .Select(i => i.CodigoEmpleado.Trim())
                .Where(c => !string.IsNullOrEmpty(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var listaEmpleados = await _db.Empleados
                .AsNoTracking()
                .Where(e => codigosEnExcel.Contains(e.Codigo))
                .ToListAsync();
            var empleadosMap = listaEmpleados.ToDictionary(e => e.Codigo.Trim(), StringComparer.OrdinalIgnoreCase);

            int codigosNoEncontrados = NominaEmpleadoValidator.EnriquecerConCatalogo(itemsNomina, empleadosMap);

            decimal totalDevengado = itemsNomina.Sum(i => i.TotalDevengado);
            decimal totalDeducciones = itemsNomina.Sum(i => i.TotalDeducciones);
            decimal totalNeto = itemsNomina.Sum(i => i.NetoAPagar);

            string quincenaSugerida = TipoPagoNomina.NormalizarQuincena(itemsNomina.FirstOrDefault()?.Quincena);
            int mesSugerido = DateTime.UtcNow.Month;
            return Results.Ok(new
            {
                totalRegistros = itemsNomina.Count,
                codigosNoEncontrados,
                quincenaSugerida, 
                mesSugerido, 
                resumenTotales = new
                {
                    totalDevengado,
                    totalDeducciones,
                    totalNeto
                },
                items = itemsNomina
            });
        }

        private static bool ValidarFirmaYSeguridadExcel(Stream stream, string extension, out string? error)
        {
            error = null;
            Span<byte> header = stackalloc byte[4];
            if (stream.Read(header) < 4)
            {
                error = "El archivo Excel está corrupto o incompleto.";
                return false;
            }

            if (extension == ".xlsx")
            {
                // Firma ZIP (PK\x03\x04)
                bool esZip = header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04;
                if (!esZip)
                {
                    error = "El contenido del archivo no corresponde a un archivo .xlsx válido.";
                    return false;
                }

                stream.Position = 0;
                try
                {
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
                    if (archive.Entries.Count > MaxZipEntries)
                    {
                        error = "El archivo .xlsx contiene demasiadas entradas internas.";
                        return false;
                    }

                    long totalUncompressed = 0;
                    foreach (var entry in archive.Entries)
                    {
                        totalUncompressed += entry.Length;
                        if (totalUncompressed > MaxUncompressedZipBytes)
                        {
                            error = "El archivo .xlsx excede el tamaño máximo descomprimido permitido.";
                            return false;
                        }
                    }
                }
                catch (InvalidDataException)
                {
                    error = "El archivo .xlsx está dañado o tiene un formato comprimido inválido.";
                    return false;
                }

                return true;
            }

            // Firma OLE2 (.xls): D0 CF 11 E0
            bool esOle2 = header[0] == 0xD0 && header[1] == 0xCF && header[2] == 0x11 && header[3] == 0xE0;
            if (!esOle2)
            {
                error = "El contenido del archivo no corresponde a un archivo .xls válido.";
                return false;
            }

            return true;
        }
    }
}