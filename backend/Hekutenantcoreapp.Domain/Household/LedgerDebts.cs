namespace Hekutenantcoreapp.Domain.Household;

public record LedgerDebt(Guid? Debtor, Guid? Creditor, long Amount);

// Works out who owes whom. What each account is owed or owes in total is certain. A loan also says
// who the other account is, but an adjustment changes one account alone, so adding up the loans
// is not enough: a loan paid back with two adjustments would look unpaid forever.
public static class LedgerDebts
{
    // Balances: the credit of each account. Loans: what loans and repayments say Other owes Account.
    public static List<LedgerDebt> Find(
        IReadOnlyDictionary<Guid, long> balances, IEnumerable<(Guid Account, Guid Other, long Credit)> loans)
    {
        var known = loans
            .Select(l => l.Account.CompareTo(l.Other) < 0 ? l : (Account: l.Other, Other: l.Account, Credit: -l.Credit))
            .GroupBy(l => (l.Account, l.Other))
            .Select(g => (g.Key.Account, g.Key.Other, Credit: g.Sum(l => l.Credit)))
            .Where(l => l.Credit != 0)
            .Select(l => l.Credit > 0
                ? (Creditor: l.Account, Debtor: l.Other, Amount: l.Credit)
                : (Creditor: l.Other, Debtor: l.Account, Amount: -l.Credit))
            .OrderByDescending(l => l.Amount).ThenBy(l => l.Creditor).ThenBy(l => l.Debtor)
            .ToList();

        // The part of each balance that the loans don't explain.
        var rest = balances.ToDictionary(b => b.Key, b => b.Value);
        foreach (var (creditor, debtor, amount) in known)
        {
            rest[creditor] = rest.GetValueOrDefault(creditor) - amount;
            rest[debtor] = rest.GetValueOrDefault(debtor) + amount;
        }

        var result = new List<LedgerDebt>();
        foreach (var (creditor, debtor, amount) in known)
        {
            // Adjusted on both sides: this much was paid back.
            var paid = Math.Clamp(Math.Min(-rest[creditor], rest[debtor]), 0, amount);
            rest[creditor] += paid;
            rest[debtor] -= paid;
            if (amount > paid) result.Add(new(debtor, creditor, amount - paid));
        }

        foreach (var (account, amount) in rest.Where(r => r.Value > 0).OrderByDescending(r => r.Value).ThenBy(r => r.Key).ToList())
        {
            // The same amount on one single other account: both are the two sides of one debt.
            var same = rest.Where(r => r.Value == -amount).Select(r => r.Key).ToList();
            var isOnlyOne = same.Count == 1 && rest.Count(r => r.Value == amount) == 1;
            result.Add(new(isOnlyOne ? same[0] : null, account, amount));
            if (isOnlyOne) rest[same[0]] = 0;
        }
        result.AddRange(rest.Where(r => r.Value < 0).OrderBy(r => r.Value).ThenBy(r => r.Key).Select(r => new LedgerDebt(r.Key, null, -r.Value)));
        return result;
    }
}
