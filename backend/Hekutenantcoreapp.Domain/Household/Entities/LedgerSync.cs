using System.ComponentModel.DataAnnotations.Schema;

using Hekutenantcoreapp.Domain.Common;

namespace Hekutenantcoreapp.Domain.Household.Entities;

// The last change number given out, one row per household: whoever saves holds it until the save ends, so
// numbers become visible in order and a phone can't skip one that was still being saved.
[Table("ledger_change_counters")]
public class LedgerChangeCounter : ITenantScoped
{
    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("last_number")]
    public long LastNumber { get; set; }
}

// A change already received from a phone. When the answer gets lost the phone sends the change
// again, and this is how it is recognised.
[Table("ledger_synced_changes")]
public class LedgerSyncedChange : ITenantScoped
{
    [Column("tenant_id")]
    public int TenantId { get; set; }

    // Chosen by the phone.
    [Column("change_id")]
    public Guid ChangeId { get; set; }

    [Column("record_id")]
    public Guid RecordId { get; set; }

    // The version the record got.
    [Column("version")]
    public int Version { get; set; }

    [Column("received_at")]
    public DateTime ReceivedAt { get; set; }
}
