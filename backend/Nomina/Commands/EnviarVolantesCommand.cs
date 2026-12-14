using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using backend.Common;
using backend.Data;
using backend.DTOs;
using backend.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace backend.Application.Features.Nomina.Commands
{
    public record EnviarVolantesCommand(
        List<NominaItemDto> Items,
        string ConceptoPeriodo
    );
    public class EnviarVolantesCommandHandler
    {
        private readonly IPdfService _pdfService;
        private readonly IEmailService _emailService;
        private readonly AppDbContext _db;
        private readonly ICryptoService _cryptoService;
        public EnviarVolantesCommandHandler(
            IPdfService pdfService,
            IEmailService emailService,
            AppDbContext db,
            ICryptoService cryptoService)
        {
            _pdfService = pdfService;
            _emailService = emailService;
            _db = db;
            _cryptoService = cryptoService;
        }

        public async Task<IResult> HandleAsync(EnviarVolantesCommand command)
        {
            if (command.Items == null || command.Items.Count == 0)
            {
                return Results.BadRequest(new { mensaje = "No hay elementos de nómina para enviar." });
            }

            // Cargar configuración SMTP directamente desde la base de datos (anti-SSRF)
            var config = await _db.Configuraciones.AsNoTracking().FirstOrDefaultAsync();
            if (config == null || string.IsNullOrWhiteSpace(config.SmtpServer) || string.IsNullOrWhiteSpace(config.SmtpPassword))
            {
                return Results.BadRequest(new { mensaje = "La configuración SMTP del sistema no está completa. Configúrela antes de enviar volantes." });
            }

            var smtpConfig = new SmtpSettings
            {
                Server = config.SmtpServer,
                Port = config.SmtpPort,
                SenderName = config.SmtpSenderName,
                SenderEmail = config.SmtpSenderEmail,
                Username = config.SmtpUsername,
                Password = _cryptoService.Decrypt(config.SmtpPassword),
                EnableSsl = config.SmtpEnableSsl
            };

            // 2. Validar existencia y correos reales en la BD (anti-Open Relay y sin N+1)
            var codigosSolicitados = command.Items
                .Select(i => i.CodigoEmpleado?.Trim())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var empleadosBd = await _db.Empleados
                .AsNoTracking()
                .Where(e => codigosSolicitados.Contains(e.Codigo))
                .ToDictionaryAsync(e => e.Codigo, StringComparer.OrdinalIgnoreCase);

            var noRegistrados = command.Items
                .Where(i => string.IsNullOrWhiteSpace(i.CodigoEmpleado) || !empleadosBd.ContainsKey(i.CodigoEmpleado.Trim()))
                .ToList();

            if (noRegistrados.Count > 0)
            {
                var codigos = string.Join(", ", noRegistrados.Select(i => i.CodigoEmpleado));
                return Results.BadRequest(new
                {
                    mensaje = $"No se pueden enviar los volantes porque existen {noRegistrados.Count} empleados no registrados en el catálogo: {codigos}"
                });
            }

            var tasks = new List<EmailTaskDto>();
            foreach (var item in command.Items)
            {
                var empleadoReal = empleadosBd[item.CodigoEmpleado.Trim()];
                var emailReal = empleadoReal.Email?.Trim();

                if (string.IsNullOrWhiteSpace(emailReal) || !emailReal.Contains("@"))
                    continue;

                var pdfBytes = _pdfService.GenerarVolantePdf(item, command.ConceptoPeriodo);
                tasks.Add(new EmailTaskDto
                {
                    CodigoEmpleado = empleadoReal.Codigo,
                    NombreEmpleado = !string.IsNullOrWhiteSpace(empleadoReal.Nombres)
                        ? empleadoReal.Nombres
                        : (item.NombreEmpleado ?? "Empleado"),
                    EmailDestinatario = emailReal,
                    PdfBytes = pdfBytes,
                    NetoPagado = item.NetoAPagar,
                    TotalDevengado = item.TotalDevengado,
                    TotalDeducciones = item.TotalDeducciones
                });
            }

            var resultados = await _emailService.EnviarVolantesMasivosAsync(tasks, command.ConceptoPeriodo, smtpConfig);
            int exitosos = resultados.Count(r => r.Exitoso);
            int fallidos = resultados.Count(r => !r.Exitoso);

            if (fallidos > 0)
            {
                var fallosDetalle = string.Join("; ", resultados.Where(r => !r.Exitoso).Select(r => $"{r.Email}: {r.MensajeError}"));
                Console.WriteLine($"[EnviarVolantesCommandHandler] {fallidos} envíos fallidos: {fallosDetalle}");
            }
            else
            {
                Console.WriteLine($"[EnviarVolantesCommandHandler] Todos los correos ({exitosos}) enviados correctamente.");
            }

            if (exitosos > 0)
            {
                var hoy = DateTime.Now;
                var periodo = await _db.NominaPeriodos
                    .Where(p => p.Mes == hoy.Month)
                    .OrderByDescending(p => p.FechaProcesado)
                    .FirstOrDefaultAsync();

                if (periodo != null)
                {
                    periodo.FechaCorreosEnviados = DateTime.Now;
                    await _db.SaveChangesAsync();
                }
            }

            return Results.Ok(new
            {
                mensaje = $"Proceso finalizado. {exitosos} enviados, {fallidos} fallidos.",
                exitosos,
                fallidos,
                detalles = resultados
            });
        }
    }
}