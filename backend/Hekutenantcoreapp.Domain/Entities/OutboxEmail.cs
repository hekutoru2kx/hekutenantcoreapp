using System.ComponentModel.DataAnnotations.Schema;
using Hekutenantcoreapp.Domain.Enums;

namespace Hekutenantcoreapp.Domain.Entities;

// An email waiting to be sent, or the record of one that was. Written by the request that needs the
// email and sent afterwards by EmailOutboxHostedService, so a slow or failing mail server never
// breaks the request. Not an AuditableEntity: it is infrastructure, not business data.
[Table("outbox_emails")]
public class OutboxEmail
{
    [Column("id")]
    public int Id { get; set; }

    [Column("to_email")]
    public string ToEmail { get; set; } = string.Empty;

    [Column("subject")]
    public string Subject { get; set; } = string.Empty;

    // Encrypted, because some emails carry a temporary password or a confirmation link. Erased as
    // soon as the email is sent or given up on.
    [Column("encrypted_body")]
    public string? EncryptedBody { get; set; }

    // Which encryption key the body was written with. A local run can share its database with
    // production; each instance only picks up the emails it is able to read.
    [Column("key_id")]
    public string KeyId { get; set; } = string.Empty;

    [Column("status")]
    public OutboxEmailStatus Status { get; set; } = OutboxEmailStatus.Pending;

    [Column("attempt_count")]
    public int AttemptCount { get; set; }

    [Column("next_attempt_at")]
    public DateTime NextAttemptAt { get; set; }

    [Column("last_error")]
    public string? LastError { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("sent_at")]
    public DateTime? SentAt { get; set; }
}
