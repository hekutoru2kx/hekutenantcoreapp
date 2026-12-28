using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;

namespace Hekutenantcoreapp.Domain.Household;

// The accounting rules, with no database or language involved.
public static class LedgerRules
{
    // Far below the largest whole number JavaScript can hold exactly, even after adding many up.
    public const long MaxAmount = 100_000_000_000_000;

    public const int MinYear = 2000;
    public const int MaxYear = 2100;

    public static bool NeedsTarget(LedgerTransactionType type) =>
        type is LedgerTransactionType.Transfer or LedgerTransactionType.Loan or LedgerTransactionType.Repayment;

    public static bool NeedsCategory(LedgerTransactionType type) =>
        type is LedgerTransactionType.Income or LedgerTransactionType.Expense;

    public static bool IsValidPeriod(int code) =>
        code / 100 is >= MinYear and <= MaxYear && code % 100 is >= 1 and <= 12;

    public static bool IsValidDate(DateOnly date) => date.Year is >= MinYear and <= MaxYear;

    // The key of the message to show, or null when everything is fine. Amount is always positive,
    // except in an adjustment, where amount (cash) and credit carry their own sign.
    public static string? FindProblem(
        LedgerTransactionType type, LedgerAccount source, LedgerAccount? target, long amount, long credit)
    {
        // Not Math.Abs: it throws for long.MinValue.
        if (amount is > MaxAmount or < -MaxAmount || credit is > MaxAmount or < -MaxAmount) return "AmountTooLarge";

        if (type == LedgerTransactionType.Adjustment)
        {
            if (amount == 0 && credit == 0) return "AdjustmentEmpty";
            return source.Type == LedgerAccountType.Person && amount != 0 ? "PersonAccountHasNoCash" : null;
        }

        if (amount <= 0) return "AmountNotPositive";

        if (NeedsTarget(type))
        {
            if (target == null) return "TargetAccountRequired";
            if (target.Id == source.Id) return "SameAccount";
            if (target.CurrencyCode != source.CurrencyCode) return "CurrencyMismatch";
        }

        var usesPersonAccount = source.Type == LedgerAccountType.Person ||
            (NeedsTarget(type) && target!.Type == LedgerAccountType.Person);
        return usesPersonAccount && type is not (LedgerTransactionType.Loan or LedgerTransactionType.Repayment)
            ? "PersonAccountOnlyDebts"
            : null;
    }

    // Call only when FindProblem returned null.
    public static List<LedgerEntry> CreateEntries(
        LedgerTransactionType type, LedgerAccount source, LedgerAccount? target, long amount, long credit) => type switch
    {
        LedgerTransactionType.Income => [Entry(source, 0, amount, 0)],
        LedgerTransactionType.Expense => [Entry(source, 0, -amount, 0)],
        LedgerTransactionType.Adjustment => [Entry(source, 0, amount, credit)],
        LedgerTransactionType.Transfer => [Entry(source, 0, -amount, 0), Entry(target!, 1, amount, 0)],
        // The one who hands the money over is owed that much more (or owes that much less), so a
        // loan and its repayment are the same operation in opposite directions.
        LedgerTransactionType.Loan or LedgerTransactionType.Repayment =>
            [Entry(source, 0, -amount, amount), Entry(target!, 1, amount, -amount)],
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    // The positive amount the user typed, or the signed cash and credit of an adjustment.
    public static (long Amount, long Credit) ReadAmounts(LedgerTransactionType type, LedgerEntry first) =>
        type == LedgerTransactionType.Adjustment
            ? (first.Cash, first.Credit)
            : (Math.Max(Math.Abs(first.Cash), Math.Abs(first.Credit)), 0);

    private static LedgerEntry Entry(LedgerAccount account, int position, long cash, long credit) => new()
    {
        Id = Guid.CreateVersion7(),
        AccountId = account.Id,
        Position = position,
        Cash = account.Type == LedgerAccountType.Person ? 0 : cash,
        Credit = credit
    };
}
