namespace Hekutenantcoreapp.Domain.Household.Models;

public enum LedgerReportGroup
{
    Category,
    Event,
    Location,
    Actor,
    Account,
    Period
}

public class LedgerReportQuery
{
    public LedgerReportGroup GroupBy { get; set; }
    // Both included. Empty: no limit.
    public int? FromPeriod { get; set; }
    public int? ToPeriod { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? LocationId { get; set; }
    public Guid? EventId { get; set; }
    public int? ActorPersonId { get; set; }
}

// Other: money that moved without being income or expense (transfers, loans, adjustments), so
// Income - Expense + Other is always the real change in the money.
public record LedgerReportAmounts(long Income, long Expense, long Other);

// Id: null for the transactions that have no category, event...
public record LedgerReportGroupResult(string? Id, string? Name, LedgerReportAmounts Amounts);

public record LedgerReportPeriodResult(int Code, LedgerReportAmounts Amounts);

public record LedgerReportCurrencyResult(
    string CurrencyCode, LedgerReportAmounts Total,
    IReadOnlyList<LedgerReportGroupResult> Groups, IReadOnlyList<LedgerReportPeriodResult> Periods);

// FirstPeriod and LastPeriod: every period in use, whatever the filters, to choose a range from.
public record LedgerReportResult(int? FirstPeriod, int? LastPeriod, IReadOnlyList<LedgerReportCurrencyResult> Currencies);

// One side is null when nobody wrote down who the other account is.
public record LedgerDebtResult(string CurrencyCode, string? Debtor, string? Creditor, long Amount);
