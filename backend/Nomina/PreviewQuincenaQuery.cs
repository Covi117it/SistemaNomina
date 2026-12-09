using System;
using System.IO;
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

            var extension = Path.GetExtension(query.File.FileName).ToLowerInvariant();
            if (extension != ".xlsx" && extension != ".xls")
            {
                return Results.BadRequest(new { mensaje = "El archivo debe tener formato .xlsx o .xls." });
            }

            using var stream = query.File.OpenReadStream();
            var itemsNomina = await _excelService.ProcesarExcelNominaAsync(stream);

            if (itemsNomina.Count == 0)
            {
                return Results.BadRequest(new { mensaje = "No se encontraron registros de nómina válidos en el archivo Excel." });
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
    }
}