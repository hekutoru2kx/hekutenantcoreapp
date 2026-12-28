using Hekutenantcoreapp.Domain.Household.Enums;

namespace Hekutenantcoreapp.Domain.Household.Models;

public record CurrencyResult(string Code, int DecimalDigits);

// Balances are always added up from the entries, never stored. Pending transactions are left out
// of Cash and Credit and shown apart.
public record LedgerAccountResult(
    Guid Id, int Version, string Name, LedgerAccountType Type, string CurrencyCode, int? PersonId, bool IsActive,
    long Cash, long Credit, long PendingCash, long PendingCredit);

public record LedgerCatalogItemResult(Guid Id, int Version, string Name, bool IsActive);

public record LedgerActorResult(int PersonId, string Name);

// Everything the transaction form and filters need, in one request.
public record LedgerOptionsResult(
    IReadOnlyList<CurrencyResult> Currencies,
    IReadOnlyList<LedgerAccountResult> Accounts,
    IReadOnlyList<LedgerCatalogItemResult> Categories,
    IReadOnlyList<LedgerCatalogItemResult> Locations,
    IReadOnlyList<LedgerCatalogItemResult> Events,
    IReadOnlyList<LedgerActorResult> Actors,
    int? CurrentPersonId,
    IReadOnlyList<int> ClosedPeriods);

public record LedgerPeriodTotalResult(string CurrencyCode, long Income, long Expense);

public record LedgerPeriodResult(
    int Code, LedgerPeriodStatus Status, DateTime? ClosedAt, int TransactionCount, int PendingCount,
    IReadOnlyList<LedgerPeriodTotalResult> Totals);

public record LedgerEntryResult(Guid AccountId, string AccountName, string CurrencyCode, long Cash, long Credit);

public record LedgerTransactionResult(
    Guid Id, int Version, LedgerTransactionType Type, LedgerTransactionStatus Status, DateOnly Date, int PeriodCode,
    bool PeriodClosed, long Amount, long Credit, string Description, string? Comments,
    int? ActorPersonId, string? ActorName, Guid? CategoryId, string? CategoryName,
    Guid? LocationId, string? LocationName, Guid? EventId, string? EventName,
    IReadOnlyList<LedgerEntryResult> Entries);
