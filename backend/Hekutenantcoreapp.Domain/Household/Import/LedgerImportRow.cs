namespace Hekutenantcoreapp.Domain.Household.Import;

// One row of the spreadsheet, already read but not judged. Amounts are minor units.
public record LedgerImportRow(
    int Number, string Account, int? PeriodCode, string? Actor, string? Target, string? Category, string? Place,
    string? Description, DateOnly? Date, string DateText, long? Cash, long? Credit, bool IsClosed, string? Comments, string? Currency)
{
    // Identifies the row by its content, so importing the file again skips what is already there.
    // Set by LedgerImportPlanner; it becomes the id of the entry the row creates.
    public Guid Key { get; init; }
}
