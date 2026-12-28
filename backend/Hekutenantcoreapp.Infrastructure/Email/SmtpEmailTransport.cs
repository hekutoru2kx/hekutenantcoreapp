using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace Hekutenantcoreapp.Infrastructure.Email;

public class SmtpEmailTransport : IEmailTransport
{
    private const int TimeoutMilliseconds = 30_000;
    private readonly IConfiguration _configuration;

    public SmtpEmailTransport(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_configuration["Email:SmtpHost"])
        && !string.IsNullOrWhiteSpace(_configuration["Email:FromAddress"]);

    public async Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken)
    {
        var port = int.Parse(_configuration["Email:SmtpPort"] ?? "587");
        var user = _configuration["Email:SmtpUser"];

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_configuration["Email:FromName"] ?? string.Empty, _configuration["Email:FromAddress"]!));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new TextPart("html") { Text = body };

        using var client = new SmtpClient { Timeout = TimeoutMilliseconds };
        await client.ConnectAsync(_configuration["Email:SmtpHost"]!, port, GetSecurity(port), cancellationToken);
        if (!string.IsNullOrEmpty(user))
            await client.AuthenticateAsync(user, _configuration["Email:SmtpPassword"] ?? string.Empty, cancellationToken);
        var result = await client.SendAsync(new SendRequest(message), cancellationToken);
        if (result.RejectedRecipients.Count > 0)
            throw new InvalidOperationException($"The mail server rejected the recipient: {result.ResponseText}");

        // The server has accepted the email by now. A failure while saying goodbye must not count as
        // a failed send, or the email would be sent twice.
        try { await client.DisconnectAsync(true, CancellationToken.None); }
        catch (Exception) { }
    }

    // Always encrypted unless Email:SmtpSecurity (a SecureSocketOptions name) says otherwise, which
    // is only meant for a local test server.
    private SecureSocketOptions GetSecurity(int port) =>
        Enum.TryParse<SecureSocketOptions>(_configuration["Email:SmtpSecurity"], ignoreCase: true, out var configured)
            ? configured
            : port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
}
