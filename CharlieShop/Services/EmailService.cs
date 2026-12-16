using CharlieShop.Models;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Mail;

namespace CharlieShop.Services
{
    public class EmailService
    {
        private readonly EmailSettings _settings;
        private readonly ILogger<EmailService> _logger;

        public EmailService(
            IOptions<EmailSettings> options,
            ILogger<EmailService> logger)
        {
            _settings = options.Value;
            _logger = logger;
        }

        public async Task SendAsync(
            string destination,
            string subject,
            string body)
        {
            if (string.IsNullOrWhiteSpace(destination) || destination.Length > 254)
                throw new ArgumentException("El destinatario no es válido.", nameof(destination));
            if (!MailAddress.TryCreate(destination, out _))
                throw new ArgumentException("El destinatario no es válido.", nameof(destination));
            if (string.IsNullOrWhiteSpace(subject) || subject.Length > 200)
                throw new ArgumentException("El asunto no es válido.", nameof(subject));
            if (body is null || body.Length > 100_000)
                throw new ArgumentException("El contenido del correo no es válido.", nameof(body));

            try
            {
                using var message = new MailMessage();

                message.From = new MailAddress(
                    _settings.From,
                    "Charlie Shop");

                message.To.Add(destination);

                message.Subject = subject;
                message.Body = body;
                message.IsBodyHtml = true;

                using var smtp = new SmtpClient(
                    _settings.Host,
                    _settings.Port);

                smtp.EnableSsl = true;
                smtp.UseDefaultCredentials = false;

                smtp.Credentials = new NetworkCredential(
                    _settings.Username,
                    _settings.Password);

                using var cancellation =
                    new CancellationTokenSource(
                        TimeSpan.FromSeconds(5));

                await smtp.SendMailAsync(
                    message,
                    cancellation.Token);

                _logger.LogInformation(
                    "Correo enviado correctamente.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "No fue posible enviar el correo. El sistema continuara normalmente.");
            }
        }
    }
}