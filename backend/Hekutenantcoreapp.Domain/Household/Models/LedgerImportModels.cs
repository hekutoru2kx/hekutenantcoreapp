using Hekutenantcoreapp.Domain.Household.Enums;

namespace Hekutenantcoreapp.Domain.Household.Models;

public record LedgerImportAccountResult(string Name, LedgerAccountType Type, bool IsNew, long Cash, long Credit);

// SuggestedPersonId: the only registered person with that first name, if any.
public record LedgerImportActorResult(string Name, int RowCount, int? SuggestedPersonId);

// Skipped: the row is not imported. Otherwise it is, and the message explains what was corrected.
public record LedgerImportNoteResult(int Row, string Message, bool Skipped);

// The same shape describes the preview (what would happen) and the import (what happened).
public record LedgerImportResult(
    int RowCount, int AlreadyImportedRows, int NewRows, int TransactionCount,
    IReadOnlyDictionary<LedgerTransactionType, int> TransactionsByType,
    IReadOnlyList<LedgerImportAccountResult> Accounts,
    IReadOnlyList<string> NewCategories, IReadOnlyList<string> NewLocations, IReadOnlyList<string> NewEvents,
    IReadOnlyList<LedgerImportActorResult> Actors, IReadOnlyList<LedgerActorResult> People,
    IReadOnlyList<int> PeriodsToClose, IReadOnlyList<LedgerImportNoteResult> Notes, string CurrencyCode);

// Who each name in the sheet is: a registered person, someone new, or nobody (neither is set).
public class LedgerImportActorChoice
{
    public string Name { get; set; } = string.Empty;
    public int? PersonId { get; set; }
    public bool CreatePerson { get; set; }
}
