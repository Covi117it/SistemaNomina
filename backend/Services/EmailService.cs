using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using backend.DTOs;
using MailKit.Security;
using MimeKit;
using MailKitSmtpClient = MailKit.Net.Smtp.SmtpClient;

namespace backend.Services
{
    public class EmailService : IEmailService
    {
        private readonly IHttpClientFactory _httpClientFactory;

        public EmailService(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;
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

                var senderDisplayName = string.IsNullOrWhiteSpace(settings.SenderName) || settings.SenderName.Contains("Institucional")
                    ? "Enfoco Nómina"
                    : settings.SenderName;

                var message = new MimeMessage();
                message.From.Add(new MailboxAddress(senderDisplayName, settings.SenderEmail));
                message.To.Add(new MailboxAddress(task.NombreEmpleado, task.EmailDestinatario));

                message.Subject = $"Comprobante de pago - {conceptoPeriodo} - ENFOCO NÓMINA";

                var bodyBuilder = new BodyBuilder
                {
                    HtmlBody = $@"
                         <div style='font-family: ""Roboto"", -apple-system, BlinkMacSystemFont, ""Segoe UI"", Arial, sans-serif; color: #1e293b; max-width: 600px; margin: 0 auto; border: 1px solid #e2e8f0; border-radius: 16px; padding: 32px 28px; background-color: #ffffff; line-height: 1.5;'>
                            <!-- Encabezado con línea verde -->
                            <div style='text-align: center; border-bottom: 2px solid #10b981; padding-bottom: 18px;'>
                                <h2 style='color: #0f172a; margin: 0; font-size: 22px; font-weight: 800; letter-spacing: -0.3px;'>ENFOCO NÓMINA</h2>
                                <p style='color: #64748b; font-size: 13px; font-weight: 500; margin: 4px 0 0 0;'>Comprobante Oficial de Pago Quincenal</p>
                            </div>

                            <!-- Saludo y Período -->
                            <div style='padding-top: 24px; padding-bottom: 16px;'>
                                <p style='margin: 0; font-size: 14px; color: #64748b;'>Hola, <strong style='color: #0f172a; font-weight: 700;'>{task.NombreEmpleado}</strong></p>
                                <p style='margin: 4px 0 0 0; font-size: 13px; color: #64748b;'>Se ha emitido tu volante de pago correspondiente a la <strong style='color: #1e293b;'>{conceptoPeriodo}</strong>.</p>
                            </div>

                            <!-- Hero Metric Card: Neto Pagado -->
                            <div style='background-color: #f8fafc; border: 1px solid #e2e8f0; border-radius: 14px; padding: 22px; margin: 12px 0 20px 0;'>
                                <table style='width: 100%; border-collapse: collapse; margin-bottom: 8px;'>
                                    <tr>
                                        <td style='font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: 0.5px; color: #64748b; padding: 0;'>Neto Acreditado</td>
                                        <td style='text-align: right; padding: 0;'>
                                            <span style='font-size: 11px; font-weight: 700; color: #047857; background-color: #ecfdf5; border: 1px solid #a7f3d0; padding: 2px 8px; border-radius: 9999px;'>Acreditado</span>
                                        </td>
                                    </tr>
                                </table>
                                
                                <div style='font-size: 28px; font-weight: 900; color: #0f172a; letter-spacing: -0.5px;'>
                                    RD$ {task.NetoPagado:N2}
                                </div>

                                <!-- Resumen en 2 columnas sobrio -->
                                <table style='width: 100%; border-collapse: collapse; margin-top: 16px; border-top: 1px solid #e2e8f0; font-size: 12px;'>
                                    <tr>
                                        <td style='padding-top: 12px; color: #64748b; vertical-align: top;'>
                                            Total Devengado:
                                            <strong style='color: #0f172a; display: block; font-size: 13px; margin-top: 2px;'>RD$ {task.TotalDevengado:N2}</strong>
                                        </td>
                                        <td style='padding-top: 12px; text-align: right; color: #64748b; vertical-align: top;'>
                                            Total Deducciones:
                                            <strong style='color: #475569; display: block; font-size: 13px; margin-top: 2px;'>- RD$ {task.TotalDeducciones:N2}</strong>
                                        </td>
                                    </tr>
                                </table>
                            </div>

                            <!-- Indicador del PDF adjunto -->
                            <div style='background-color: #f1f5f9; border-radius: 10px; padding: 12px 16px; font-size: 12px; color: #475569;'>
                                <table style='width: 100%; border-collapse: collapse;'>
                                    <tr>
                                        <td style='vertical-align: middle; padding: 0;'>
                                            <span style='display: inline-block; width: 8px; height: 8px; border-radius: 50%; background-color: #10b981; margin-right: 6px;'></span>
                                            Comprobante detallado firmado en el <strong>PDF adjunto</strong>
                                        </td>
                                        <td style='text-align: right; color: #94a3b8; font-size: 11px; font-family: monospace; padding: 0;'>
                                            Volante_Pago_{task.CodigoEmpleado}.pdf
                                        </td>
                                    </tr>
                                </table>
                            </div>

                            <!-- Footer ultra-discreto -->
                            <div style='margin-top: 28px; padding-top: 16px; border-top: 1px solid #f1f5f9; text-align: center; font-size: 11px; color: #94a3b8;'>
                                ENFOCO • Sistema Institucional de Gestión y Nómina
                            </div>
                        </div>
                    "
                };

                if (task.PdfBytes != null && task.PdfBytes.Length > 0)
                {
                    bodyBuilder.Attachments.Add($"Volante_Pago_{task.CodigoEmpleado}.pdf", 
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

       public async Task<List<EmailSendResultDto>> EnviarVolantesMasivosAsync(List<EmailTaskDto> tasks, string conceptoPeriodo, SmtpSettings settings)
        {
            var resultados = new List<EmailSendResultDto>();

            for (int i = 0; i < tasks.Count; i++)
            {
               var task = tasks[i];

               var res = await EnviarVolanteIndividualAsync(task, conceptoPeriodo, settings);
                resultados.Add(res);

                if (i < tasks.Count - 1)
                {
                    await Task.Delay(300);
                } 
            }
            return resultados;
        }

        private async Task<EmailSendResultDto> EnviarViaBrevoApiAsync(EmailTaskDto task, string conceptoPeriodo, SmtpSettings settings)
        {
            var httpClient = _httpClientFactory.CreateClient();
            httpClient.DefaultRequestHeaders.Add("api-key", settings.Password.Trim());
            httpClient.DefaultRequestHeaders.Add("accept", "application/json");

            var htmlContent = $@"
                 <div style='font-family: ""Roboto"", -apple-system, BlinkMacSystemFont, ""Segoe UI"", Arial, sans-serif; color: #1e293b; max-width: 600px; margin: 0 auto; border: 1px solid #e2e8f0; border-radius: 16px; padding: 32px 28px; background-color: #ffffff; line-height: 1.5;'>
                    <!-- Encabezado con línea verde -->
                    <div style='text-align: center; border-bottom: 2px solid #10b981; padding-bottom: 18px;'>
                        <h2 style='color: #0f172a; margin: 0; font-size: 22px; font-weight: 800; letter-spacing: -0.3px;'>ENFOCO NÓMINA</h2>
                        <p style='color: #64748b; font-size: 13px; font-weight: 500; margin: 4px 0 0 0;'>Comprobante Oficial de Pago Quincenal</p>
                    </div>

                    <!-- Saludo y Período -->
                    <div style='padding-top: 24px; padding-bottom: 16px;'>
                        <p style='margin: 0; font-size: 14px; color: #64748b;'>Hola, <strong style='color: #0f172a; font-weight: 700;'>{task.NombreEmpleado}</strong></p>
                        <p style='margin: 4px 0 0 0; font-size: 13px; color: #64748b;'>Se ha emitido tu volante de pago correspondiente a la <strong style='color: #1e293b;'>{conceptoPeriodo}</strong>.</p>
                    </div>

                    <!-- Hero Metric Card: Neto Pagado -->
                    <div style='background-color: #f8fafc; border: 1px solid #e2e8f0; border-radius: 14px; padding: 22px; margin: 12px 0 20px 0;'>
                        <table style='width: 100%; border-collapse: collapse; margin-bottom: 8px;'>
                            <tr>
                                <td style='font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: 0.5px; color: #64748b; padding: 0;'>Neto Acreditado</td>
                                <td style='text-align: right; padding: 0;'>
                                    <span style='font-size: 11px; font-weight: 700; color: #047857; background-color: #ecfdf5; border: 1px solid #a7f3d0; padding: 2px 8px; border-radius: 9999px;'>Acreditado</span>
                                </td>
                            </tr>
                        </table>
                        
                        <div style='font-size: 28px; font-weight: 900; color: #0f172a; letter-spacing: -0.5px;'>
                            RD$ {task.NetoPagado:N2}
                        </div>

                        <!-- Resumen en 2 columnas sobrio -->
                        <table style='width: 100%; border-collapse: collapse; margin-top: 16px; border-top: 1px solid #e2e8f0; font-size: 12px;'>
                            <tr>
                                <td style='padding-top: 12px; color: #64748b; vertical-align: top;'>
                                    Total Devengado:
                                    <strong style='color: #0f172a; display: block; font-size: 13px; margin-top: 2px;'>RD$ {task.TotalDevengado:N2}</strong>
                                </td>
                                <td style='padding-top: 12px; text-align: right; color: #64748b; vertical-align: top;'>
                                    Total Deducciones:
                                    <strong style='color: #475569; display: block; font-size: 13px; margin-top: 2px;'>- RD$ {task.TotalDeducciones:N2}</strong>
                                </td>
                            </tr>
                        </table>
                    </div>

                    <!-- Indicador del PDF adjunto -->
                    <div style='background-color: #f1f5f9; border-radius: 10px; padding: 12px 16px; font-size: 12px; color: #475569;'>
                        <table style='width: 100%; border-collapse: collapse;'>
                            <tr>
                                <td style='vertical-align: middle; padding: 0;'>
                                    <span style='display: inline-block; width: 8px; height: 8px; border-radius: 50%; background-color: #10b981; margin-right: 6px;'></span>
                                    Comprobante detallado firmado en el <strong>PDF adjunto</strong>
                                </td>
                                <td style='text-align: right; color: #94a3b8; font-size: 11px; font-family: monospace; padding: 0;'>
                                    Volante_Pago_{task.CodigoEmpleado}.pdf
                                </td>
                            </tr>
                        </table>
                    </div>

                    <!-- Footer ultra-discreto -->
                    <div style='margin-top: 28px; padding-top: 16px; border-top: 1px solid #f1f5f9; text-align: center; font-size: 11px; color: #94a3b8;'>
                        ENFOCO • Sistema Institucional de Gestión y Nómina
                    </div>
                </div>
            ";

            var brevoSenderName = string.IsNullOrWhiteSpace(settings.SenderName) || settings.SenderName.Contains("Institucional")
                ? "Enfoco Nómina"
                : settings.SenderName;

            var payload = new
            {
                sender = new { name = brevoSenderName, email = settings.SenderEmail },
                to = new[] { new { email = task.EmailDestinatario, name = task.NombreEmpleado } },
                subject = $"Comprobante de pago - {conceptoPeriodo} - ENFOCO NÓMINA",
                htmlContent = htmlContent,
                attachment = task.PdfBytes != null && task.PdfBytes.Length > 0 ? new[]
                {
                    new
                    {
                        name = $"Volante_Pago_{task.CodigoEmpleado}.pdf",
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
    }
}
