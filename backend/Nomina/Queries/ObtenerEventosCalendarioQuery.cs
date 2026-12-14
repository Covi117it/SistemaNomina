using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using backend.Data;
using backend.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace backend.Application.Features.Nomina.Queries
{
    public record ObtenerEventosCalendarioQuery(int? Anio, int? Mes);

    public class ObtenerEventosCalendarioQueryHandler
    {
        private readonly AppDbContext _db;

        public ObtenerEventosCalendarioQueryHandler(AppDbContext db)
        {
            _db = db;
        }

        public async Task<IResult> HandleAsync(ObtenerEventosCalendarioQuery query)
        {
            var hoy = DateTime.Now;
            int targetAnio = query.Anio.HasValue && query.Anio.Value > 0 ? query.Anio.Value : hoy.Year;
            int targetMes = query.Mes.HasValue && query.Mes.Value >= 1 && query.Mes.Value <= 12 ? query.Mes.Value : hoy.Month;

            int daysInTargetMonth = DateTime.DaysInMonth(targetAnio, targetMes);
            int assignedPayrollDay = hoy.Day <= 15 ? 15 : Math.Min(30, daysInTargetMonth);
            string currentQuincenaCode = hoy.Day <= 15 ? "1Q" : "2Q";
            string quincenaLabel = hoy.Day <= 15 ? "1ra Quincena" : "2da Quincena";

            var culture = new CultureInfo("es-ES");
            string nombreMes = culture.DateTimeFormat.GetMonthName(targetMes);
            nombreMes = char.ToUpper(nombreMes[0]) + nombreMes.Substring(1);



            var eventosList = new List<object>();

            var inicioAnio = new DateTime(targetAnio, 1, 1);
            var finAnio = inicioAnio.AddYears(1);
            var inicioMes = new DateTime(targetAnio, targetMes, 1);
            var finMes = inicioMes.AddMonths(1);

            bool nominaProcesadaEnDiaAsignado = false;
            int totalEmpleadosPeriodoActual = 0;
            try
            {
                // Proyección ligera sin Include(Detalles) para evitar over-fetching
                var periodoResumen = await _db.NominaPeriodos
                    .AsNoTracking()
                    .Where(p => p.FechaProcesado >= inicioAnio && p.FechaProcesado < finAnio && p.Mes == targetMes && p.Quincena == currentQuincenaCode)
                    .Select(p => new { TotalEmpleados = p.Detalles.Count })
                    .FirstOrDefaultAsync();

                if (periodoResumen != null)
                {
                    nominaProcesadaEnDiaAsignado = true;
                    totalEmpleadosPeriodoActual = periodoResumen.TotalEmpleados;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Warning] No se pudieron cargar los periodos de nómina: {ex.Message}");
            }

            // Reglas de estado para eventos automáticos
            bool correosEnviadosEnDiaAsignado = false;

            int effectiveReminderDay = (hoy.Year == targetAnio && hoy.Month == targetMes && hoy.Day > assignedPayrollDay && !nominaProcesadaEnDiaAsignado) 
                ? hoy.Day 
                : assignedPayrollDay;
            string effectiveDateStr = $"{targetAnio}-{targetMes:D2}-{effectiveReminderDay:D2}";

            // Evento automático para supervisar y procesar quincena
            if (targetAnio == hoy.Year && targetMes == hoy.Month)
            {
                if (nominaProcesadaEnDiaAsignado)
                {
                    eventosList.Add(new
                    {
                        id = "auto-1",
                        day = assignedPayrollDay,
                        dateStr = $"{targetAnio}-{targetMes:D2}-{assignedPayrollDay:D2}",
                        time = "Procesada",
                        startTime = "07:00",
                        title = $"Supervisión de Quincena ({quincenaLabel})",
                        description = $"Quincena procesada exitosamente ({totalEmpleadosPeriodoActual} empleados)",
                        badge = "COMPLETADO",
                        eventType = "payroll-completed"
                    });
                }
                else
                {
                    eventosList.Add(new
                    {
                        id = "auto-1",
                        day = effectiveReminderDay,
                        dateStr = effectiveDateStr,
                        time = "07:00 AM - Carga Límite",
                        startTime = "07:00",
                        title = $"Supervisión de Quincena ({quincenaLabel})",
                        description = $"Fecha programada para cargar y procesar la {quincenaLabel} de {nombreMes}",
                        badge = "QUINCENAL PENDIENTE",
                        eventType = "payroll-pending",
                        actionText = "Procesar"
                    });
                }
                // Evento automático para despacho de volantes por correo
                if (!correosEnviadosEnDiaAsignado)
                {
                    eventosList.Add(new
                    {
                        id = "auto-2",
                        day = effectiveReminderDay,
                        dateStr = effectiveDateStr,
                        time = "08:00 AM - Despacho",
                        startTime = "08:00",
                        title = "Enviar Volantes de Pago",
                        description = "Generación y envío masivo de comprobantes PDF al correo de cada empleado",
                        badge = "CORREOS PDF",
                        eventType = "pdf-dispatch",
                        actionText = "Despachar"
                    });
                }
            }

            // Eventos personalizados creados por usuarios
            try
            {
                var eventosUsuarios = await _db.EventosRecordatorios
                    .Where(e => e.FechaHora >= inicioMes && e.FechaHora < finMes)
                    .OrderBy(e => e.FechaHora)
                    .AsNoTracking()
                    .ToListAsync();

                foreach (var evt in eventosUsuarios)
                {
                    eventosList.Add(new
                    {
                        id = evt.Id.ToString(),
                        day = evt.FechaHora.Day,
                        dateStr = evt.FechaHora.ToString("yyyy-MM-dd"),
                        time = evt.FechaHora.ToString("hh:mm tt"),
                        startTime = evt.FechaHora.ToString("HH:mm"),
                        title = evt.Titulo,
                        subtitle = evt.Subtitulo,
                        description = evt.Descripcion,
                        badge = evt.Prioridad,
                        eventType = evt.TipoEvento,
                        priority = evt.Prioridad,
                        attachmentName = evt.AdjuntoNombre,
                        actionText = evt.TextoAccion,
                    });
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Warning] No se pudieron cargar los eventos personalizados: {ex.Message}");
            }

            return Results.Ok(new
            {
                anio = targetAnio,
                mes = targetMes,
                nombreMes = nombreMes,
                nextPayrollDay = assignedPayrollDay,
                nextPayrollMonth = hoy.Month,
                nextPayrollQuincenaLabel = quincenaLabel,
                eventos = eventosList
            });
        }
    }
}
