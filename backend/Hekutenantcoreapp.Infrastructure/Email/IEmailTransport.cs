namespace Hekutenantcoreapp.Infrastructure.Email;

// Delivers one email now. Only the outbox uses it; the rest of the app queues through IEmailService.
public interface IEmailTransport
{
    bool IsConfigured { get; }
    Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken);
}
