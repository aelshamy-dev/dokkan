using Dokkan.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace Dokkan.Infrastructure.Email;

/// <summary>Development email sender: writes the email to the log. A real SMTP sender comes with the Complaints module.</summary>
public sealed partial class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        LogEmail(to, subject);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Email to {To}: {Subject}")]
    private partial void LogEmail(string to, string subject);
}
