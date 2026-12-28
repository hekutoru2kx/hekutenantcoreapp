using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Hekutenantcoreapp.Infrastructure.Email;

public class EmailOutboxProcessor
{
    // Waits after the 1st, 2nd, ... failed attempt. One more attempt than waits.
    private static readonly TimeSpan[] RetryDelays =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)];

    public static readonly int MaxAttempts = RetryDelays.Length + 1;

    // How long an email being sent is reserved for this instance. If the app stops halfway, another
    // attempt starts after this time. Longer than SmtpEmailTransport can take.
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    // Longer than a day: an idle app is unloaded, and the daily health check is what wakes it.
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(48);
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    private const int BatchSize = 50;
    private const int MaxErrorLength = 1000;

    private readonly HekutenantcoreappDbContext _context;
    private readonly IEmailTransport _transport;
    private readonly EmailBodyProtector _protector;
    private readonly ICategoryLogger _logger;
    private readonly TimeProvider _time;

    public EmailOutboxProcessor(HekutenantcoreappDbContext context, IEmailTransport transport, EmailBodyProtector protector, ICategoryLogger logger, TimeProvider time)
    {
        _context = context;
        _transport = transport;
        _protector = protector;
        _logger = logger;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task SendDueAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var now = Now;
            var ids = await _context.OutboxEmails
                .Where(e => e.Status == OutboxEmailStatus.Pending
                    && e.KeyId == _protector.KeyId
                    && e.AttemptCount < MaxAttempts
                    && e.NextAttemptAt <= now)
                .OrderBy(e => e.NextAttemptAt).ThenBy(e => e.Id)
                .Select(e => e.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            if (ids.Count == 0) return;

            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _context.ChangeTracker.Clear();
                await SendOneAsync(id, cancellationToken);
            }
        }
    }

    private async Task SendOneAsync(int id, CancellationToken cancellationToken)
    {
        var email = await _context.OutboxEmails.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (email is not { Status: OutboxEmailStatus.Pending } || email.NextAttemptAt > Now) return;

        // Reserve it first. AttemptCount is a concurrency token, so if another instance reserved it
        // at the same moment, this save fails and that instance sends it.
        email.AttemptCount++;
        email.NextAttemptAt = Now + Lease;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return;
        }

        try
        {
            await _transport.SendAsync(email.ToEmail, email.Subject, _protector.Unprotect(email.EncryptedBody!), cancellationToken);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw; // The app is stopping: the email is tried again when the reservation ends.
        }
        catch (Exception ex)
        {
            await RecordFailureAsync(email, ex);
            return;
        }

        email.Status = OutboxEmailStatus.Sent;
        email.SentAt = Now;
        email.EncryptedBody = null;
        email.LastError = null;
        // Not cancellable: the email is already out, and losing this would send it again.
        await _context.SaveChangesAsync(CancellationToken.None);
        _logger.Log(LogCategory.Integration, LogLevel.Information, $"Email {email.Id} sent");
    }

    private async Task RecordFailureAsync(OutboxEmail email, Exception exception)
    {
        email.LastError = exception.Message.Length > MaxErrorLength ? exception.Message[..MaxErrorLength] : exception.Message;
        var givingUp = email.AttemptCount >= MaxAttempts;
        if (givingUp)
        {
            email.Status = OutboxEmailStatus.Failed;
            email.EncryptedBody = null;
        }
        else
        {
            email.NextAttemptAt = Now + RetryDelays[email.AttemptCount - 1];
        }
        await _context.SaveChangesAsync(CancellationToken.None);

        _logger.Log(LogCategory.Integration, givingUp ? LogLevel.Error : LogLevel.Warning,
            $"Email {email.Id} failed on attempt {email.AttemptCount} of {MaxAttempts}" + (givingUp ? "; giving up" : "; it will be tried again"),
            exception);
    }

    public async Task CleanUpAsync(CancellationToken cancellationToken)
    {
        _context.ChangeTracker.Clear();
        var tooOld = Now - MaxAge;
        var expired = await _context.OutboxEmails
            .Where(e => e.Status == OutboxEmailStatus.Pending && e.CreatedAt < tooOld)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        foreach (var email in expired)
        {
            email.Status = OutboxEmailStatus.Failed;
            email.EncryptedBody = null;
            email.LastError ??= "Not sent in time";
        }

        var retentionLimit = Now - Retention;
        _context.OutboxEmails.RemoveRange(await _context.OutboxEmails
            .Where(e => e.Status != OutboxEmailStatus.Pending && e.CreatedAt < retentionLimit)
            .Take(BatchSize)
            .ToListAsync(cancellationToken));

        await _context.SaveChangesAsync(cancellationToken);

        foreach (var email in expired)
            _logger.Log(LogCategory.Integration, LogLevel.Error, $"Email {email.Id} was not sent in time; giving up");
    }
}
