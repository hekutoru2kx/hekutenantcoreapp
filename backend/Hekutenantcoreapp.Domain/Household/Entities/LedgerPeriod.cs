using System.ComponentModel.DataAnnotations.Schema;
using Hekutenantcoreapp.Domain.Common;
using Hekutenantcoreapp.Domain.Household.Enums;

namespace Hekutenantcoreapp.Domain.Household.Entities;

// Only periods that were closed at least once have a row: a period without one is open. The code
// itself is the key (one per household), so two phones that use a new month offline can't create it twice.
[Table("ledger_periods")]
public class LedgerPeriod : AuditableEntity, ITenantScoped, IVersioned, IHouseholdChange
{
    // Year and month as one number: 202612.
    [Column("code")]
    public int Code { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("status")]
    public LedgerPeriodStatus Status { get; set; }

    [Column("closed_at")]
    public DateTime? ClosedAt { get; set; }

    [Column("version")]
    public int Version { get; set; }

    [Column("change_number")]
    public long ChangeNumber { get; set; }
}
