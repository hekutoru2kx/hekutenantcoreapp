using System.ComponentModel.DataAnnotations;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Models;

namespace Hekutenantcoreapp.Domain.Household.Models;

// Id: chosen by the client when creating (a phone without network needs it), optional.
// Version: the version the client was looking at, ignored when creating.

public class SaveLedgerAccountRequest
{
    public Guid? Id { get; set; }
    public int Version { get; set; }
    [MaxLength(100)] public string Name { get; set; } = string.Empty;
    public LedgerAccountType Type { get; set; }
    [MaxLength(3)] public string CurrencyCode { get; set; } = string.Empty;
    public int? PersonId { get; set; }
    public bool IsActive { get; set; } = true;
}

public class SaveLedgerCatalogItemRequest
{
    public Guid? Id { get; set; }
    public int Version { get; set; }
    [MaxLength(100)] public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public class SaveLedgerTransactionRequest
{
    public Guid? Id { get; set; }
    public int Version { get; set; }
    public LedgerTransactionType Type { get; set; }
    public LedgerTransactionStatus Status { get; set; } = LedgerTransactionStatus.Confirmed;
    public DateOnly Date { get; set; }
    public int PeriodCode { get; set; }
    // Where the money comes from; the only account of an income, expense or adjustment.
    public Guid AccountId { get; set; }
    public Guid? TargetAccountId { get; set; }
    // Minor units. Positive, except in an adjustment.
    public long Amount { get; set; }
    // Minor units, adjustments only.
    public long Credit { get; set; }
    [MaxLength(300)] public string Description { get; set; } = string.Empty;
    [MaxLength(2000)] public string? Comments { get; set; }
    public int? ActorPersonId { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? LocationId { get; set; }
    public Guid? EventId { get; set; }
}

public class LedgerTransactionQuery : PagedQuery
{
    public string? SortBy { get; set; } = "date";
    public Guid? AccountId { get; set; }
    public int? PeriodCode { get; set; }
    // Both included; used when coming from a report.
    public int? FromPeriod { get; set; }
    public int? ToPeriod { get; set; }
    public LedgerTransactionType? Type { get; set; }
    public LedgerTransactionStatus? Status { get; set; }
    public int? ActorPersonId { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? LocationId { get; set; }
    public Guid? EventId { get; set; }
}
