using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Infrastructure.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Hekutenantcoreapp.Infrastructure.BackgroundServices;

// Sends queued emails: at startup, right after one is queued, and every CheckInterval for retries.
public class EmailOutboxHostedService : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CleanUpInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EmailOutboxSignal _signal;
    private readonly IEmailTransport _transport;
    private readonly ICategoryLogger _logger;
    private DateTime _lastCleanUpAt = DateTime.MinValue;

    public EmailOutboxHostedService(IServiceScopeFactory scopeFactory, EmailOutboxSignal signal, IEmailTransport transport, ICategoryLogger logger)
    {
        _scopeFactory = scopeFactory;
        _signal = signal;
        _transport = transport;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_transport.IsConfigured)
        {
            _logger.Log(LogCategory.Integration, LogLevel.Error,
                "Email:SmtpHost or Email:FromAddress is not set: queued emails will NOT be sent by this instance");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<EmailOutboxProcessor>();
                await processor.SendDueAsync(stoppingToken);

                if (DateTime.UtcNow - _lastCleanUpAt >= CleanUpInterval)
                {
                    await processor.CleanUpAsync(stoppingToken);
                    _lastCleanUpAt = DateTime.UtcNow;
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.Log(LogCategory.Integration, LogLevel.Error, "The email queue could not be processed", ex);
            }
            catch (Exception)
            {
                return;
            }

            try { await _signal.WaitAsync(CheckInterval, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
