namespace Hekutenantcoreapp.Domain.Interfaces;

public interface IEmailService
{
    // Queues the email; it is sent in the background, with retries. Called inside
    // IUnitOfWork.InTransactionAsync, the email is only kept if the whole operation succeeds.
    Task SendAsync(string toEmail, string subject, string body);
}
