using System.ComponentModel.DataAnnotations.Schema;

namespace Hekutenantcoreapp.Domain.Entities;

// A phone that stays signed in. It holds a token that can only be exchanged for a new access token;
// here is just its hash. The token changes on every use, see DeviceSessionService.
// Not an AuditableEntity: it is infrastructure, not business data.
[Table("device_sessions")]
public class DeviceSession
{
    [Column("id")]
    public Guid Id { get; set; }

    [Column("user_id")]
    public string UserId { get; set; } = string.Empty;

    // The tenant the phone is working in, so that a refresh stays there. Null until one is chosen.
    [Column("tenant_id")]
    public int? TenantId { get; set; }

    // As the phone calls itself, so its owner can recognise it in the list.
    [Column("device_name")]
    public string DeviceName { get; set; } = string.Empty;

    [Column("token_hash")]
    public string TokenHash { get; set; } = string.Empty;

    [Column("previous_token_hash")]
    public string? PreviousTokenHash { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("last_used_at")]
    public DateTime LastUsedAt { get; set; }

    [Column("expires_at")]
    public DateTime ExpiresAt { get; set; }

    [Column("revoked_at")]
    public DateTime? RevokedAt { get; set; }
}
