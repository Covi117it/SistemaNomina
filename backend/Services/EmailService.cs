using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using backend.Common;
using backend.DTOs;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;
using MailKitSmtpClient = MailKit.Net.Smtp.SmtpClient;

namespace backend.Services
{
    public class EmailService : IEmailService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IHttpClientFactory httpClientFactory, ILogger<EmailService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public async Task<EmailSendResultDto> EnviarVolanteIndividualAsync(EmailTaskDto task, string conceptoPeriodo,
        SmtpSettings settings)
        {
            Console.WriteLine($"[EmailService] Iniciando envío para {task.NombreEmpleado} ({task.EmailDestinatario})...");
            Console.WriteLine($"[EmailService] Config: Servidor={settings.Server}, Puerto={settings.Port}, SenderEmail={settings.SenderEmail}, SenderName={settings.SenderName}, SSL={settings.EnableSsl}, PassLen={settings.Password?.Length ?? 0}");

            try
            {
                if (!string.IsNullOrWhiteSpace(settings.Password) && settings.Password.Trim().StartsWith("xkeysib-"))
                {
                    Console.WriteLine("[EmailService] Detectada API Key de Brevo (xkeysib-). Enviando vía Brevo API...");
                    return await EnviarViaBrevoApiAsync(task, conceptoPeriodo, settings);
                }

                var correo = ConstruirContenidoCorreo(task, conceptoPeriodo, settings);

                var message = new MimeMessage();
                message.From.Add(new MailboxAddress(correo.SenderName, settings.SenderEmail));
                message.To.Add(new MailboxAddress(task.NombreEmpleado, task.EmailDestinatario));

                message.Subject = correo.Subject;

                var bodyBuilder = new BodyBuilder
                {
                    HtmlBody = correo.HtmlBody
                };

                if (task.PdfBytes != null && task.PdfBytes.Length > 0)
                {
                    bodyBuilder.Attachments.Add(correo.AttachmentName,
                    task.PdfBytes, ContentType.Parse("application/pdf")
                    );
                }

                message.Body = bodyBuilder.ToMessageBody();

                using var client = new MailKitSmtpClient();

                // Desactivar verificación de revocación de certificados para compatibilidad con macOS Keychain
                client.CheckCertificateRevocation = false;
                client.Timeout = 15000;

                var socketOptions = settings.Port == 465 
                    ? SecureSocketOptions.SslOnConnect 
                    : (settings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.None);

                await client.ConnectAsync(settings.Server, settings.Port, socketOptions);

                
                if (!string.IsNullOrWhiteSpace(settings.Username) &&
                !string.IsNullOrWhiteSpace(settings.Password))
                {
                    await client.AuthenticateAsync(settings.Username, settings.Password);
                }

                await client.SendAsync(message);
                await client.DisconnectAsync(true);

                Console.WriteLine($"[EmailService] ¡ÉXITO! Correo enviado a {task.EmailDestinatario}");

                return new EmailSendResultDto
                {
                    CodigoEmpleado = task.CodigoEmpleado,
                    Email = task.EmailDestinatario,
                    Exitoso = true
                };
            }

            catch (Exception ex)
            {
                Console.WriteLine($"[EmailService ERROR] Falló el envío a {task.EmailDestinatario}: {ex.GetType().Name} - {ex.Message}");
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"[EmailService INNER ERROR] {ex.InnerException.GetType().Name} - {ex.InnerException.Message}");
                }

                return new EmailSendResultDto
                {
                    CodigoEmpleado = task.CodigoEmpleado,
                    Email = task.EmailDestinatario,
                    Exitoso = false,
                    MensajeError = ex.Message
                };
            }
        }    

        public async Task<List<EmailSendResultDto>> EnviarVolantesMasivosAsync(
            List<EmailTaskDto> tasks,
            string conceptoPeriodo,
            SmtpSettings settings)
        {
            if (tasks == null || tasks.Count == 0)
                return new List<EmailSendResultDto>();

            // Ruta rápida 1: Brevo REST API con concurrencia controlada (máx. 4 en paralelo)
            if (!string.IsNullOrWhiteSpace(settings.Password) && settings.Password.Trim().StartsWith("xkeysib-"))
            {
                return await EnviarMasivoViaBrevoApiAsync(tasks, conceptoPeriodo, settings);
            }

            // Ruta rápida 2: SMTP reutilizando UNA sola conexión TCP + TLS + AUTH para todo el lote
            return await EnviarMasivoViaSmtpAsync(tasks, conceptoPeriodo, settings);
        }

        private async Task<List<EmailSendResultDto>> EnviarMasivoViaBrevoApiAsync(
            List<EmailTaskDto> tasks,
            string conceptoPeriodo,
            SmtpSettings settings)
        {
            using var semaphore = new SemaphoreSlim(4);
            var tareas = tasks.Select(async task =>
            {
                await semaphore.WaitAsync();
                try
                {
                    return await EnviarViaBrevoApiAsync(task, conceptoPeriodo, settings);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            return (await Task.WhenAll(tareas)).ToList();
        }

        private async Task<List<EmailSendResultDto>> EnviarMasivoViaSmtpAsync(
            List<EmailTaskDto> tasks,
            string conceptoPeriodo,
            SmtpSettings settings)
        {
            var resultados = new List<EmailSendResultDto>(tasks.Count);
            using var client = new MailKitSmtpClient();
            client.CheckCertificateRevocation = false;
            client.Timeout = 15000;

            var socketOptions = settings.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : (settings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.None);

            try
            {
                await ConectarYAutenticarSmtpAsync(client, settings, socketOptions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al conectar/autenticar con servidor SMTP {Server}:{Port}", settings.Server, settings.Port);
                return tasks.Select(t => new EmailSendResultDto
                {
                    CodigoEmpleado = t.CodigoEmpleado,
                    Email = t.EmailDestinatario,
                    Exitoso = false,
                    MensajeError = "No se pudo establecer conexión con el servidor SMTP."
                }).ToList();
            }

            try
            {
                foreach (var task in tasks)
                {
                    try
                    {
                        if (!client.IsConnected)
                        {
                            await ConectarYAutenticarSmtpAsync(client, settings, socketOptions);
                        }

                        var message = ConstruirMimeMessage(task, conceptoPeriodo, settings);
                        await client.SendAsync(message);

                        resultados.Add(new EmailSendResultDto
                        {
                            CodigoEmpleado = task.CodigoEmpleado,
                            Email = task.EmailDestinatario,
                            Exitoso = true
                        });
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Error al enviar volante a {Email}", task.EmailDestinatario);
                        resultados.Add(new EmailSendResultDto
                        {
                            CodigoEmpleado = task.CodigoEmpleado,
                            Email = task.EmailDestinatario,
                            Exitoso = false,
                            MensajeError = "Error al enviar el correo al destinatario."
                        });
                    }
                }
            }
            finally
            {
                if (client.IsConnected)
                {
                    try { await client.DisconnectAsync(true); } catch { /* ignore cleanup error */ }
                }
            }

            return resultados;
        }

        private static async Task ConectarYAutenticarSmtpAsync(
            MailKitSmtpClient client,
            SmtpSettings settings,
            SecureSocketOptions socketOptions)
        {
            await client.ConnectAsync(settings.Server, settings.Port, socketOptions);
            if (!string.IsNullOrWhiteSpace(settings.Username) && !string.IsNullOrWhiteSpace(settings.Password))
            {
                await client.AuthenticateAsync(settings.Username, settings.Password);
            }
        }

        private static MimeMessage ConstruirMimeMessage(EmailTaskDto task, string conceptoPeriodo, SmtpSettings settings)
        {
            var correo = ConstruirContenidoCorreo(task, conceptoPeriodo, settings);

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(correo.SenderName, settings.SenderEmail));
            message.To.Add(new MailboxAddress(task.NombreEmpleado, task.EmailDestinatario));
            message.Subject = correo.Subject;

            var bodyBuilder = new BodyBuilder { HtmlBody = correo.HtmlBody };
            if (task.PdfBytes != null && task.PdfBytes.Length > 0)
            {
                bodyBuilder.Attachments.Add(correo.AttachmentName, task.PdfBytes, ContentType.Parse("application/pdf"));
            }

            message.Body = bodyBuilder.ToMessageBody();
            return message;
        }

        private async Task<EmailSendResultDto> EnviarViaBrevoApiAsync(EmailTaskDto task, string conceptoPeriodo, SmtpSettings settings)
        {
            var httpClient = _httpClientFactory.CreateClient();
            httpClient.DefaultRequestHeaders.Add("api-key", settings.Password.Trim());
            httpClient.DefaultRequestHeaders.Add("accept", "application/json");

            var correo = ConstruirContenidoCorreo(task, conceptoPeriodo, settings);

            var payload = new
            {
                sender = new { name = correo.SenderName, email = settings.SenderEmail },
                to = new[] { new { email = task.EmailDestinatario, name = task.NombreEmpleado } },
                subject = correo.Subject,
                htmlContent = correo.HtmlBody,
                attachment = task.PdfBytes != null && task.PdfBytes.Length > 0 ? new[]
                {
                    new
                    {
                        name = correo.AttachmentName,
                        content = Convert.ToBase64String(task.PdfBytes)
                    }
                } : null
            };

            var response = await httpClient.PostAsJsonAsync("https://api.brevo.com/v3/smtp/email", payload);
            if (response.IsSuccessStatusCode)
            {
                Console.WriteLine($"[EmailService Brevo] ¡ÉXITO! Correo enviado a {task.EmailDestinatario}");
                return new EmailSendResultDto
                {
                    CodigoEmpleado = task.CodigoEmpleado,
                    Email = task.EmailDestinatario,
                    Exitoso = true
                };
            }

            var errContent = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"[EmailService Brevo ERROR] StatusCode: {response.StatusCode}, Detalle: {errContent}");
            return new EmailSendResultDto
            {
                CodigoEmpleado = task.CodigoEmpleado,
                Email = task.EmailDestinatario,
                Exitoso = false,
                MensajeError = $"Brevo API Error: {response.StatusCode} - {errContent}"
            };
        }

        private static (string SenderName, string Subject, string AttachmentName, string HtmlBody) ConstruirContenidoCorreo(
            EmailTaskDto task, string conceptoPeriodo, SmtpSettings settings)
        {
            bool esRegalia = TipoPagoNomina.EsConceptoRegalia(conceptoPeriodo);
            var senderName = string.IsNullOrWhiteSpace(settings.SenderName) || settings.SenderName.Contains("Institucional")
                ? "Enfoco Nómina"
                : settings.SenderName;
            var subject = esRegalia
                ? $"Comprobante de Regalía Pascual - {conceptoPeriodo} - ENFOCO NÓMINA"
                : $"Comprobante de pago - {conceptoPeriodo} - ENFOCO NÓMINA";
            var attachmentName = esRegalia
                ? $"Volante_Regalia_Pascual_{task.CodigoEmpleado}.pdf"
                : $"Volante_Pago_{task.CodigoEmpleado}.pdf";
            var htmlBody = GenerarCuerpoHtmlVolante(task, conceptoPeriodo, esRegalia);

            return (senderName, subject, attachmentName, htmlBody);
        }

        private static string GenerarCuerpoHtmlVolante(EmailTaskDto task, string conceptoPeriodo, bool esRegalia = false)
        {
            string nombreSeguro = System.Net.WebUtility.HtmlEncode(task.NombreEmpleado);
            string conceptoSeguro = System.Net.WebUtility.HtmlEncode(conceptoPeriodo);

            string mensajePeriodo = esRegalia
                ? $"Se ha emitido tu comprobante de pago correspondiente a tu <strong style='color: #0f172a;'>{conceptoSeguro}</strong>."
                : $"Se ha emitido tu volante de pago correspondiente a la <strong style='color: #0f172a;'>{conceptoSeguro}</strong>.";

            return $@"
                 <div style='font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", Roboto, Helvetica, Arial, sans-serif; color: #1e293b; max-width: 600px; margin: 0 auto; border: 1px solid #e2e8f0; border-radius: 16px; padding: 32px 28px; background-color: #ffffff; line-height: 1.5;'>
                    <!-- Saludo y Período -->
                    <div style='padding-bottom: 4px;'>
                        <p style='margin: 0; font-size: 15px; color: #64748b;'>Hola, <strong style='color: #0f172a; font-weight: 700;'>{nombreSeguro}</strong></p>
                        <p style='margin: 6px 0 0 0; font-size: 14px; color: #64748b;'>{mensajePeriodo}</p>
                    </div>

                    <!-- Raya verde abajo del texto -->
                    <div style='height: 2.5px; background-color: #10b981; border-radius: 2px; margin-top: 20px; width: 100%;'></div>
                </div>";
        }
    }
}
