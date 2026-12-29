using System.Text.Json.Serialization;
using Hekutenantcoreapp.Domain.Household.Enums;

namespace Hekutenantcoreapp.Domain.Household.Models;

// --- What a phone receives. Deleted records come too, marked, so the phone can remove them.

public record LedgerSyncAccount(
    Guid Id, int Version, bool IsDeleted, string Name, LedgerAccountType Type, string CurrencyCode, int? PersonId, bool IsActive);

public record LedgerSyncCatalogItem(Guid Id, int Version, bool IsDeleted, string Name, bool IsActive);

public record LedgerSyncPeriod(int Code, LedgerPeriodStatus Status);

public record LedgerSyncEntry(Guid AccountId, long Cash, long Credit);

// Entries: the account chosen first, then the other one, if any.
public record LedgerSyncTransaction(
    Guid Id, int Version, bool IsDeleted, LedgerTransactionType Type, LedgerTransactionStatus Status, DateOnly Date, int PeriodCode,
    long Amount, long Credit, string Description, string? Comments, int? ActorPersonId, Guid? CategoryId, Guid? LocationId, Guid? EventId,
    DateTime CreatedAt, IReadOnlyList<LedgerSyncEntry> Entries);

// LastChange: what to send as "after" next time. HasMore: ask again right away.
// Reset: the phone knows a number this database never gave out (it was restored or replaced), so
// it must forget its copy; this answer starts again from the beginning.
// Currencies and actors are short lists and always come whole.
public record LedgerSyncChangesResult(
    long LastChange, bool HasMore, bool Reset,
    IReadOnlyList<CurrencyResult> Currencies, IReadOnlyList<LedgerActorResult> Actors, int? CurrentPersonId,
    IReadOnlyList<LedgerSyncAccount> Accounts, IReadOnlyList<LedgerSyncCatalogItem> Categories,
    IReadOnlyList<LedgerSyncCatalogItem> Locations, IReadOnlyList<LedgerSyncCatalogItem> Events,
    IReadOnlyList<LedgerSyncPeriod> Periods, IReadOnlyList<LedgerSyncTransaction> Transactions);

// --- What a phone sends.

[JsonConverter(typeof(EnumNameConverter<LedgerSyncKind>))]
public enum LedgerSyncKind
{
    Transaction,
    Account,
    Category,
    Location,
    Event
}

// One change made on the phone, in the order it was made. Version is the one the change was based
// on, 0 for a new record. Every save adds exactly 1, so a second change to the same record, made
// before sending the first, is based on that version + 1.
public class LedgerSyncChange
{
    // Stays the same when the phone sends the change again.
    public Guid ChangeId { get; set; }
    public LedgerSyncKind Kind { get; set; }
    public Guid Id { get; set; }
    public int Version { get; set; }
    public bool Delete { get; set; }
    // The one that goes with Kind; none when deleting. Their own Id and Version are ignored.
    public SaveLedgerTransactionRequest? Transaction { get; set; }
    public SaveLedgerAccountRequest? Account { get; set; }
    public SaveLedgerCatalogItemRequest? Item { get; set; }
}

[JsonConverter(typeof(EnumNameConverter<LedgerSyncStatus>))]
public enum LedgerSyncStatus
{
    // Saved, now or the first time it was sent. The phone can forget the change.
    Applied,
    // Someone else changed or deleted the record first. The person has to choose.
    Conflict,
    // Not allowed as it is (Code says why: PeriodClosed, NameTaken...). The person has to correct it.
    Rejected
}

public record LedgerSyncChangeResult(Guid ChangeId, Guid Id, LedgerSyncStatus Status, int? Version, string? Code, string? Message);
