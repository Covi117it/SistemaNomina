using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using backend.Common;
using backend.Data;
using backend.DTOs;
using backend.Models;
using backend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Application.Features.Nomina.Commands
{
    public record ProcesarQuincenaCommand(
        List<NominaItemDto> ItemsNomina,
        int? Mes,
        string? Quincena,
        string? Concepto,
        int? Anio = null
    );

    public class ProcesarQuincenaCommandHandler
    {
        private readonly AppDbContext _db;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ProcesarQuincenaCommandHandler> _logger;

        public ProcesarQuincenaCommandHandler(AppDbContext db, IServiceScopeFactory scopeFactory, ILogger<ProcesarQuincenaCommandHandler> logger)
        {
            _db = db;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public async Task<IResult> HandleAsync(ProcesarQuincenaCommand command)
        {
            if (command.ItemsNomina == null || command.ItemsNomina.Count == 0)
            {
                return Results.BadRequest(new { mensaje = "La lista de nómina enviada está vacía." });
            }

            // validación de existencia de empleados en catálogo
            var codigosUnicos = command.ItemsNomina
                                       .Select(i => i.CodigoEmpleado.Trim())
                                       .Distinct()
                                       .ToList();

            var empleadosExistentes = await _db.Empleados
                                              .Where(e => codigosUnicos.Contains(e.Codigo))
                                              .Select(e => e.Codigo)
                                              .ToListAsync();

            var codigosFaltantes = codigosUnicos.Except(empleadosExistentes, StringComparer.OrdinalIgnoreCase).ToList();
            if (codigosFaltantes.Count > 0)
            {
                return Results.BadRequest(new
                {
                    mensaje = $"No se puede guardar la nómina porque existen {codigosFaltantes.Count} códigos no registrados en el catálogo: {string.Join(", ", codigosFaltantes)}"
                });
            }

            // Datos del período
            int anioVal = (command.Anio.HasValue && command.Anio.Value >= 2000) ? command.Anio.Value : DateTime.UtcNow.Year;
            int mesVal = (command.Mes.HasValue && command.Mes.Value >= 1 && command.Mes.Value <= 12) ? command.Mes.Value : DateTime.UtcNow.Month;
            string quincenaVal = TipoPagoNomina.NormalizarQuincena(command.Quincena);
            string conceptoVal = string.IsNullOrWhiteSpace(command.Concepto)
                ? TipoPagoNomina.ConstruirConcepto(quincenaVal, mesVal)
                : command.Concepto;
            

            // Normalizar cálculos en el servidor antes de calcular los totales de cabecera y persistir
            foreach (var item in command.ItemsNomina)
            {
                item.NormalizarCalculos();
            }

            // Guardado transaccional
            await using var transaction = await _db.Database.BeginTransactionAsync();

            try
            {
                var nuevoPeriodo = new NominaPeriodo
                {
                    Anio = anioVal,
                    Mes = mesVal,
                    Quincena = quincenaVal,
                    Concepto = conceptoVal,
                    FechaProcesado = DateTime.UtcNow,
                    MontoTotalDevengado = command.ItemsNomina.Sum(i => i.TotalDevengado),
                    MontoTotalDeducciones = command.ItemsNomina.Sum(i => i.TotalDeducciones),
                    MontoTotalNeto = command.ItemsNomina.Sum(i => i.NetoAPagar),
                    Estado = "PROCESADO"
                };

                await _db.NominaPeriodos.AddAsync(nuevoPeriodo);
                await _db.SaveChangesAsync();

                var listaEmpleados = await _db.Empleados
                    .AsNoTracking()
                    .Where(e => codigosUnicos.Contains(e.Codigo))
                    .ToListAsync();
                var empMap = listaEmpleados.ToDictionary(e => e.Codigo.Trim(), StringComparer.OrdinalIgnoreCase);

                foreach (var item in command.ItemsNomina)
                {
                    empMap.TryGetValue(item.CodigoEmpleado, out var empInfo);

                    var detalle = new NominaDetalle
                    {
                        NominaPeriodoId = nuevoPeriodo.Id,
                        CodigoEmpleado = item.CodigoEmpleado,
                        NombreEmpleadoSnapshot = item.NombreEmpleado ?? empInfo?.Nombres ?? "Empleado",
                        CedulaSnapshot = empInfo?.Cedula,
                        EmailDestinatario = item.EmailDestinatario ?? empInfo?.Email,
                        SueldoPeriodo = item.SueldoBase,
                        Incentivo = item.Incentivo,
                        Reembolso = item.Reembolso,
                        HorasExtras = item.HorasExtras,
                        Prestamo = item.Prestamo,
                        CuotaCumpleanos = item.CuotaCumpleanos,
                        TotalDevengado = item.TotalDevengado,
                        SeguroVehiculo = item.SeguroVehiculo,
                        SeguroMedico = item.SeguroMedico,
                        Sfs = item.Sfs,
                        Afp = item.Afp,
                        Isr = item.Isr,
                        TotalDeducciones = item.TotalDeducciones,
                        NetoPagado = item.NetoAPagar,
                        CorreoEnviado = false
                    };

                    await _db.NominaDetalles.AddAsync(detalle);
                }

                await _db.SaveChangesAsync();
                await transaction.CommitAsync();

                // Respaldo de base de datos garantizado ÚNICAMENTE tras la confirmación exitosa de la transacción
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var backupService = scope.ServiceProvider.GetRequiredService<IMariaDbBackupService>();
                        await backupService.GenerarYSubirRespaldoAsync(nuevoPeriodo.Quincena, nuevoPeriodo.Mes, DateTime.UtcNow.Year);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error al ejecutar el respaldo automático en segundo plano tras guardar la nómina.");
                    }
                });

                return Results.Ok(new
                {
                    mensaje = $"Nómina de la quincena '{nuevoPeriodo.Quincena}' procesada y guardada en el histórico con éxito.",
                    periodoId = nuevoPeriodo.Id,
                    totalEmpleados = command.ItemsNomina.Count,
                    totalNeto = nuevoPeriodo.MontoTotalNeto
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Error al procesar y guardar la nómina.");
                return Results.Problem("Ocurrió un error interno al procesar la nómina. Intente nuevamente.");
            }
        }
    }
}