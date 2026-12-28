using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;

namespace Hekutenantcoreapp.Domain.Household.Import;

// Rows are in the order of the entries: the source account first.
public record LedgerImportTransaction(LedgerTransactionType Type, IReadOnlyList<LedgerImportRow> Rows);

// Turns spreadsheet rows into transactions, with no database involved. Whatever the grouping, each
// row changes its account by exactly its own cash and credit, so the totals always match the sheet.
public static class LedgerImportPlanner
{
    // The sheet has one column for places and events. A year in the name, or one of these words, means event.
    private static readonly string[] EventWords =
        ["ajustes", "boda", "campamento", "laboral", "navidad", "paseo", "puebleada", "viaje", "viajes"];

    private static readonly string[] MovementCategories = ["distribucion", "ajustes"];

    // Compares names without counting capitals, accents or extra spaces.
    public static string Normalize(string? text)
    {
        var letters = (text ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        return string.Join(' ', string.Concat(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    public static bool IsEvent(string place)
    {
        var words = Normalize(place).Split(' ');
        return EventWords.Contains(words[0]) || words.Any(w => w.Length == 4 && w.StartsWith("20") && w.All(char.IsAsciiDigit));
    }

    public static LedgerAccountType GuessAccountType(string name, bool hasCash)
    {
        var normalized = Normalize(name);
        if (normalized.StartsWith("cdt") || normalized.StartsWith("inversion")) return LedgerAccountType.Investment;
        return hasCash ? LedgerAccountType.Fund : LedgerAccountType.Person;
    }

    // The status is left out on purpose: a row is still the same row after its period is closed.
    // Identical rows get different keys by counting them. The household is part of the key, so two
    // households can import the same spreadsheet.
    public static List<LedgerImportRow> WithKeys(IEnumerable<LedgerImportRow> rows, int tenantId)
    {
        var seen = new Dictionary<string, int>();
        return rows.Select(r =>
        {
            var content = string.Join('\u001f', Normalize(r.Account), r.PeriodCode, Normalize(r.Actor), Normalize(r.Target),
                Normalize(r.Category), Normalize(r.Place), Normalize(r.Description), r.DateText, r.Cash, r.Credit);
            var count = seen[content] = seen.GetValueOrDefault(content) + 1;
            return r with { Key = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId}\u001f{content}\u001f{count}")).AsSpan(0, 16)) };
        }).ToList();
    }

    // accountTypes: by normalized name.
    public static List<LedgerImportTransaction> Plan(
        IReadOnlyList<LedgerImportRow> rows, IReadOnlyDictionary<string, LedgerAccountType> accountTypes)
    {
        var result = new List<LedgerImportTransaction>();
        var used = new HashSet<int>();
        var debts = new Dictionary<string, long>();
        var partners = rows.ToLookup(r => (Normalize(r.Account), r.PeriodCode));

        // Rows that name each other go first, so a row without a target can't take their partner.
        var pairs = new Dictionary<int, LedgerImportRow>();
        foreach (var needsBothNames in new[] { true, false })
            foreach (var row in rows)
            {
                if (pairs.ContainsKey(row.Number) || string.IsNullOrWhiteSpace(row.Target)) continue;
                var partner = partners[(Normalize(row.Target), row.PeriodCode)].FirstOrDefault(p =>
                    p.Number != row.Number && !pairs.ContainsKey(p.Number) && Matches(row, p, needsBothNames, accountTypes));
                if (partner == null) continue;
                pairs[row.Number] = partner;
                pairs[partner.Number] = row;
            }

        foreach (var row in rows)
        {
            if (!used.Add(row.Number)) continue;

            if (pairs.TryGetValue(row.Number, out var partner))
            {
                used.Add(partner.Number);
                var isDebt = (row.Credit ?? 0) != 0;
                var rowIsSource = isDebt ? row.Credit > 0 : row.Cash < 0;
                var (source, target) = rowIsSource ? (row, partner) : (partner, row);
                // Paying back means the account that hands over the money owed something before.
                var type = !isDebt ? LedgerTransactionType.Transfer
                    : debts.GetValueOrDefault(Normalize(source.Account)) < 0 ? LedgerTransactionType.Repayment
                    : LedgerTransactionType.Loan;
                result.Add(new(type, [source, target]));
                AddDebt(row);
                AddDebt(partner);
            }
            else
            {
                result.Add(new(SingleType(row, accountTypes), [row]));
                AddDebt(row);
            }
        }
        return result;

        void AddDebt(LedgerImportRow r) =>
            debts[Normalize(r.Account)] = debts.GetValueOrDefault(Normalize(r.Account)) + (r.Credit ?? 0);
    }

    // Money moved between accounts is neither income nor expense, even when only one side is in the sheet.
    private static LedgerTransactionType SingleType(LedgerImportRow row, IReadOnlyDictionary<string, LedgerAccountType> accountTypes)
    {
        var target = Normalize(row.Target);
        var isMovement = (row.Credit ?? 0) != 0 || row.Cash == null ||
            MovementCategories.Contains(Normalize(row.Category)) ||
            (target != Normalize(row.Account) && accountTypes.ContainsKey(target));
        return isMovement ? LedgerTransactionType.Adjustment
            : row.Cash > 0 ? LedgerTransactionType.Income
            : LedgerTransactionType.Expense;
    }

    // Two rows are one operation only when a transfer or loan would create exactly their amounts.
    private static bool Matches(
        LedgerImportRow a, LedgerImportRow b, bool needsBothNames, IReadOnlyDictionary<string, LedgerAccountType> accountTypes)
    {
        var namesBack = Normalize(b.Target) == Normalize(a.Account);
        if (!namesBack && (needsBothNames || !string.IsNullOrWhiteSpace(b.Target) || a.Date != b.Date ||
                Normalize(a.Category) != Normalize(b.Category))) return false;

        var (accountA, accountB) = (Account(a), Account(b));
        if (accountA.Id == accountB.Id) return false;

        var amount = Math.Max(Math.Abs(a.Cash ?? 0), Math.Abs(a.Credit ?? 0));
        var isDebt = (a.Credit ?? 0) != 0;
        var aIsSource = isDebt ? a.Credit > 0 : a.Cash < 0;
        var (source, target) = aIsSource ? (accountA, accountB) : (accountB, accountA);
        var type = isDebt ? LedgerTransactionType.Loan : LedgerTransactionType.Transfer;
        if (LedgerRules.FindProblem(type, source, target, amount, 0) != null) return false;

        var entries = LedgerRules.CreateEntries(type, source, target, amount, 0);
        return Fits(aIsSource ? a : b, entries[0]) && Fits(aIsSource ? b : a, entries[1]);

        static bool Fits(LedgerImportRow row, LedgerEntry entry) => (row.Cash ?? 0) == entry.Cash && (row.Credit ?? 0) == entry.Credit;

        LedgerAccount Account(LedgerImportRow row)
        {
            var name = Normalize(row.Account);
            return new LedgerAccount
            {
                Id = new Guid(MD5.HashData(Encoding.UTF8.GetBytes(name))), Type = accountTypes[name], CurrencyCode = "-"
            };
        }
    }
}
