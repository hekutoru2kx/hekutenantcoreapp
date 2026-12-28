using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Interfaces;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Hekutenantcoreapp.Infrastructure.Email;

public class OutboxEmailService : IEmailService
{
    private readonly HekutenantcoreappDbContext _context;
    private readonly EmailBodyProtector _protector;
    private readonly EmailOutboxSignal _signal;
    private readonly TimeProvider _time;

    public OutboxEmailService(HekutenantcoreappDbContext context, EmailBodyProtector protector, EmailOutboxSignal signal, TimeProvider time)
    {
        _context = context;
        _protector = protector;
        _signal = signal;
        _time = time;
    }

    public async Task SendAsync(string toEmail, string subject, string body)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var email = new OutboxEmail
        {
            ToEmail = toEmail,
            Subject = subject,
            EncryptedBody = _protector.Protect(body),
            KeyId = _protector.KeyId,
            CreatedAt = now,
            NextAttemptAt = now
        };
        _context.OutboxEmails.Add(email);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch
        {
            // Callers may carry on after a failed notification; don't leave the row behind to break
            // their next save.
            _context.Entry(email).State = EntityState.Detached;
            throw;
        }

        // Inside a transaction the row isn't visible yet; UnitOfWork notifies after the commit.
        if (_context.Database.CurrentTransaction == null) _signal.Notify();
    }
}
