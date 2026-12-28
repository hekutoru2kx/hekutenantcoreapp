using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Email;
using Hekutenantcoreapp.Infrastructure.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Hekutenantcoreapp.Tests.Infrastructure;

public class EmailOutboxTests
{
    private const string Body = "<p>Temporary password: S3cret!</p>";
    private readonly string _database = Guid.NewGuid().ToString();
    private readonly FakeTime _time = new();
    private readonly FakeTransport _transport = new();

    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeTransport : IEmailTransport
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = [];
        public Func<Task>? OnSend;
        public bool IsConfigured => true;

        public async Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken)
        {
            if (OnSend != null) await OnSend();
            Sent.Add((toEmail, subject, body));
        }
    }

    private HekutenantcoreappDbContext CreateContext() => new(
        new DbContextOptionsBuilder<HekutenantcoreappDbContext>().UseInMemoryDatabase(_database).Options,
        new HttpContextAccessor(), NullCategoryLogger.Instance);

    private static EmailBodyProtector Protector(string key = "key-one") => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = key }).Build());

    private async Task QueueAsync(string key = "key-one")
    {
        await using var context = CreateContext();
        await new OutboxEmailService(context, Protector(key), new EmailOutboxSignal(), _time).SendAsync("ana@example.com", "Welcome", Body);
    }

    private async Task RunAsync(Func<EmailOutboxProcessor, Task> run)
    {
        await using var context = CreateContext();
        await run(new EmailOutboxProcessor(context, _transport, Protector(), NullCategoryLogger.Instance, _time));
    }

    private Task SendDueAsync() => RunAsync(p => p.SendDueAsync(CancellationToken.None));

    private async Task<OutboxEmail?> LoadAsync()
    {
        await using var context = CreateContext();
        return await context.OutboxEmails.SingleOrDefaultAsync();
    }

    [Fact]
    public async Task The_Body_Is_Stored_Encrypted_Sent_As_Written_And_Then_Erased()
    {
        await QueueAsync();
        var queued = await LoadAsync();
        Assert.NotNull(queued!.EncryptedBody);
        Assert.DoesNotContain("S3cret", queued.EncryptedBody);
        Assert.DoesNotContain("S3cret", System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(queued.EncryptedBody)));

        await SendDueAsync();
        await SendDueAsync();

        Assert.Equal(("ana@example.com", "Welcome", Body), Assert.Single(_transport.Sent));
        var sent = await LoadAsync();
        Assert.Equal(OutboxEmailStatus.Sent, sent!.Status);
        Assert.NotNull(sent.SentAt);
        Assert.Null(sent.EncryptedBody);
    }

    [Fact]
    public async Task A_Failed_Email_Is_Retried_Later_And_Sent()
    {
        await QueueAsync();
        _transport.OnSend = () => throw new InvalidOperationException("server down");
        await SendDueAsync();
        _transport.OnSend = null;

        await SendDueAsync();
        Assert.Empty(_transport.Sent); // Too early.
        Assert.Equal("server down", (await LoadAsync())!.LastError);

        _time.Now += TimeSpan.FromMinutes(1);
        await SendDueAsync();
        Assert.Single(_transport.Sent);
    }

    [Fact]
    public async Task After_The_Last_Attempt_It_Is_Marked_Failed_And_The_Body_Erased()
    {
        await QueueAsync();
        var tries = 0;
        _transport.OnSend = () => { tries++; throw new InvalidOperationException("server down"); };

        for (var i = 0; i < 10; i++)
        {
            await SendDueAsync();
            _time.Now += TimeSpan.FromHours(1);
        }

        Assert.Equal(EmailOutboxProcessor.MaxAttempts, tries);
        var failed = await LoadAsync();
        Assert.Equal(OutboxEmailStatus.Failed, failed!.Status);
        Assert.Null(failed.EncryptedBody);
    }

    [Fact]
    public async Task An_Email_Being_Sent_Is_Not_Picked_Up_By_Another_Instance()
    {
        await QueueAsync();
        _transport.OnSend = () => { _transport.OnSend = null; return SendDueAsync(); };

        await SendDueAsync();

        Assert.Single(_transport.Sent);
    }

    [Fact]
    public async Task When_Two_Instances_Reserve_The_Same_Email_Only_One_Succeeds()
    {
        await QueueAsync();
        await using var first = CreateContext();
        await using var second = CreateContext();
        (await first.OutboxEmails.SingleAsync()).AttemptCount++;
        (await second.OutboxEmails.SingleAsync()).AttemptCount++;

        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task An_Email_Written_With_Another_Key_Is_Left_Alone()
    {
        await QueueAsync("another-key");

        await SendDueAsync();

        Assert.Empty(_transport.Sent);
        Assert.Equal(0, (await LoadAsync())!.AttemptCount);
    }

    [Fact]
    public async Task Clean_Up_Gives_Up_On_Old_Emails_And_Later_Deletes_Them()
    {
        await QueueAsync();
        await RunAsync(p => p.CleanUpAsync(CancellationToken.None));
        Assert.Equal(OutboxEmailStatus.Pending, (await LoadAsync())!.Status);

        _time.Now += EmailOutboxProcessor.MaxAge + TimeSpan.FromMinutes(1);
        await RunAsync(p => p.CleanUpAsync(CancellationToken.None));
        var expired = await LoadAsync();
        Assert.Equal(OutboxEmailStatus.Failed, expired!.Status);
        Assert.Null(expired.EncryptedBody);

        _time.Now += EmailOutboxProcessor.Retention;
        await RunAsync(p => p.CleanUpAsync(CancellationToken.None));
        Assert.Null(await LoadAsync());
    }
}
