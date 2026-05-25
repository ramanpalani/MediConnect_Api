using MediConnect.Core.Interfaces;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Threading.Tasks;

namespace MediConnect.Application.Services
{
    public class EmailSender : IEmailSender
    {
        // Example: If using SMTP
        private readonly IConfiguration _configuration;

        public EmailSender(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            // This is a placeholder. You need to implement actual email sending here.
            // E.g., using System.Net.Mail.SmtpClient or a third-party service like SendGrid/Mailgun.

            // Example: Logging the email instead of sending for development
            Console.WriteLine($"--- EMAIL SIMULATED ---");
            Console.WriteLine($"To: {email}");
            Console.WriteLine($"Subject: {subject}");
            Console.WriteLine($"Body: {htmlMessage}");
            Console.WriteLine($"-----------------------");

           // Example of how you might use SmtpClient(requires SMTP settings in appsettings.json)
             var smtpHost = _configuration["SmtpSettings:Host"];
            var smtpPort = int.Parse(_configuration["SmtpSettings:Port"]);
            var smtpUser = _configuration["SmtpSettings:Username"];
            var smtpPass = _configuration["SmtpSettings:Password"];
            var fromEmail = _configuration["SmtpSettings:FromEmail"];

            using (var client = new SmtpClient(smtpHost, smtpPort))
            {
                client.Credentials = new System.Net.NetworkCredential(smtpUser, smtpPass);
                client.EnableSsl = true; // Use SSL if your SMTP server requires it
                var mailMessage = new MailMessage(fromEmail,"ramanpln@gmail.com" /*email*/, subject, htmlMessage);
                mailMessage.IsBodyHtml = true;
                await client.SendMailAsync(mailMessage);
            }

            await Task.CompletedTask; // Dummy return
        }
    }
}
