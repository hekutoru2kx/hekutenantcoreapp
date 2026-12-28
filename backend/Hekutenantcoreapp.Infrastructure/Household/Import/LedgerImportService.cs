using System.Globalization;
using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Import;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using static Hekutenantcoreapp.Domain.Household.Import.LedgerImportPlanner;

namespace Hekutenantcoreapp.Infrastructure.Household.Import;

public class LedgerImportService(
    HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer, ICategoryLogger categoryLogger)
    : HouseholdServiceBase(context, localizer), ILedgerImportService
{
    private const string CurrencyCode = "COP";
    private const int CurrencyScale = 100;

    // Normalized column titles, in Spanish and English.
    private static readonly Dictionary<string, string[]> Columns = new()
    {
        ["account"] = ["cuenta transaccion", "cuenta", "account"],
        ["period"] = ["periodo", "period"],
        ["actor"] = ["gestor", "actor"],
        ["target"] = ["cuenta origen/destino", "cuenta destino", "target_account"],
        ["category"] = ["categoria", "category"],
        ["place"] = ["localizacion / evento", "localizacion", "location"],
        ["description"] = ["descripcion", "description"],
        ["date"] = ["fecha", "date"],
        ["cash"] = ["valor", "value"],
        ["credit"] = ["valor credito", "credit_value"],
        ["status"] = ["estado", "status"],
        ["comments"] = ["comentarios", "comments"],
        ["currency"] = ["moneda", "tipo moneda", "currency_type"],
    };

    private static readonly string[] RequiredColumns = ["account", "period", "description", "date", "cash"];

    private sealed record Plan(
        LedgerImportResult Result, List<LedgerImportTransaction> Transactions,
        Dictionary<string, LedgerAccount> Accounts, Dictionary<string, LedgerCategory> Categories,
        Dictionary<string, LedgerLocation> Locations, Dictionary<string, LedgerEvent> Events);

    public async Task<LedgerImportResult> PreviewAsync(Stream file) => (await PrepareAsync(file)).Result;

    // Everything is saved in one go: either the whole file enters or nothing does.
    public async Task<LedgerImportResult> ImportAsync(Stream file, IReadOnlyList<LedgerImportActorChoice> actors)
    {
        var plan = await PrepareAsync(file);
        var people = await GetPeopleAsync(actors);
        foreach (var account in plan.Accounts.Values.Where(a => a.Type == LedgerAccountType.Person && a.Person == null && a.PersonId == null))
            account.Person = people.GetValueOrDefault(Normalize(account.Name));

        // The ids go up with the rows, so transactions of the same day keep the order of the sheet.
        var start = DateTimeOffset.UtcNow;
        var position = 0;
        foreach (var planned in plan.Transactions)
        {
            var first = planned.Rows[0];
            var other = planned.Rows.Count > 1 ? planned.Rows[1] : null;
            var place = Normalize(first.Place ?? other?.Place);
            Context.Add(new LedgerTransaction
            {
                Id = Guid.CreateVersion7(start.AddMilliseconds(position++)),
                Type = planned.Type,
                Status = LedgerTransactionStatus.Confirmed,
                Date = first.Date!.Value,
                PeriodCode = first.PeriodCode!.Value,
                Description = Cut(first.Description ?? first.Category ?? first.Account, 300),
                Comments = CommentsOf(planned),
                ActorPerson = people.GetValueOrDefault(Normalize(first.Actor ?? other?.Actor)),
                Category = plan.Categories.GetValueOrDefault(Normalize(first.Category ?? other?.Category)),
                Location = plan.Locations.GetValueOrDefault(place),
                Event = plan.Events.GetValueOrDefault(place),
                Entries = planned.Rows.Select((row, index) => new LedgerEntry
                {
                    Id = row.Key,
                    Account = plan.Accounts[Normalize(row.Account)],
                    Position = index,
                    Cash = row.Cash ?? 0,
                    Credit = row.Credit ?? 0
                }).ToList()
            });
        }

        foreach (var code in plan.Result.PeriodsToClose)
            Context.Add(new LedgerPeriod { Code = code, TenantId = Context.CurrentTenantId, Status = LedgerPeriodStatus.Closed, ClosedAt = DateTime.UtcNow });

        // One line for the whole file instead of one per record.
        Context.LogEachChange = false;
        await SaveAsync();
        categoryLogger.Log(LogCategory.Business, LogLevel.Information,
            $"Ledger import: {plan.Result.NewRows} rows, {plan.Transactions.Count} transactions, {plan.Result.PeriodsToClose.Count} periods closed");
        return plan.Result;
    }

    private async Task<Plan> PrepareAsync(Stream file)
    {
        var notes = new List<LedgerImportNoteResult>();
        void Note(int row, bool skipped, string key, params object[] args) => notes.Add(new(row, Error(key, args).Message, skipped));

        var rows = WithKeys(ReadRows(file), Context.CurrentTenantId);
        var accounts = (await Context.Set<LedgerAccount>().ToListAsync()).ToDictionary(a => Normalize(a.Name));
        var newAccounts = rows.Where(r => r.Account != "").GroupBy(r => Normalize(r.Account)).Where(g => !accounts.ContainsKey(g.Key))
            .Select(g => new LedgerAccount
            {
                Id = Guid.CreateVersion7(), Name = Cut(UsualSpelling(g.Select(r => r.Account)), 100), CurrencyCode = CurrencyCode,
                Type = GuessAccountType(g.Key, g.Any(r => r.Cash != null))
            }).ToList();
        foreach (var account in newAccounts) accounts[Normalize(account.Name)] = account;

        var keys = rows.Select(r => r.Key).ToList();
        var imported = await Context.Set<LedgerEntry>().IgnoreQueryFilters([QueryFilterNames.SoftDelete]).Where(e => keys.Contains(e.Id)).Select(e => e.Id).ToHashSetAsync();
        var periods = await Context.Set<LedgerPeriod>().AsNoTracking().ToDictionaryAsync(p => p.Code, p => p.Status);

        var valid = new List<LedgerImportRow>();
        foreach (var row in rows.Where(r => !imported.Contains(r.Key)))
        {
            var problem = FindProblem(row, accounts, periods);
            if (problem != null)
            {
                Note(row.Number, true, problem);
                continue;
            }
            if (row.Date is { } date && LedgerRules.IsValidDate(date))
            {
                valid.Add(row);
                continue;
            }
            var corrected = GuessDate(row);
            Note(row.Number, false, "ImportDateCorrected", row.DateText, corrected.ToString("yyyy-MM-dd"));
            valid.Add(row with { Date = corrected });
        }

        var transactions = LedgerImportPlanner.Plan(valid, accounts.ToDictionary(a => a.Key, a => a.Value.Type));
        var categories = await GetCatalogAsync<LedgerCategory>(valid.Select(r => r.Category));
        var locations = await GetCatalogAsync<LedgerLocation>(valid.Select(r => r.Place).Where(p => p != null && !IsEvent(p)));
        var events = await GetCatalogAsync<LedgerEvent>(valid.Select(r => r.Place).Where(p => p != null && IsEvent(p)));
        var people = await Context.Persons.AsNoTracking().OrderBy(p => p.FirstName).ThenBy(p => p.LastName).ToListAsync();

        var usedAccounts = valid.ToLookup(r => Normalize(r.Account));
        var isNewAccount = newAccounts.Select(a => a.Id).ToHashSet();
        var result = new LedgerImportResult(
            rows.Count, imported.Count, valid.Count, transactions.Count,
            transactions.GroupBy(t => t.Type).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
            accounts.Where(a => usedAccounts.Contains(a.Key)).OrderBy(a => a.Value.Name, StringComparer.Ordinal)
                .Select(a => new LedgerImportAccountResult(a.Value.Name, a.Value.Type, isNewAccount.Contains(a.Value.Id),
                    usedAccounts[a.Key].Sum(r => r.Cash ?? 0), usedAccounts[a.Key].Sum(r => r.Credit ?? 0))).ToList(),
            NewNames(categories), NewNames(locations), NewNames(events),
            valid.Where(r => r.Actor != null).GroupBy(r => Normalize(r.Actor)).OrderByDescending(g => g.Count()).Select(g =>
            {
                var matches = people.Where(p => Normalize(p.FirstName).Split(' ')[0] == g.Key || Normalize($"{p.FirstName} {p.LastName}") == g.Key).ToList();
                return new LedgerImportActorResult(UsualSpelling(g.Select(r => r.Actor!)), g.Count(), matches.Count == 1 ? matches[0].Id : null);
            }).ToList(),
            people.Select(p => new LedgerActorResult(p.Id, $"{p.FirstName} {p.LastName}".Trim())).ToList(),
            // A period with a row here was already closed, or reopened on purpose: leave it alone.
            rows.Where(r => r.PeriodCode is { } c && LedgerRules.IsValidPeriod(c)).GroupBy(r => r.PeriodCode!.Value)
                .Where(g => !periods.ContainsKey(g.Key) && g.All(r => r.IsClosed)).Select(g => g.Key).Order().ToList(),
            notes, CurrencyCode);
        return new Plan(result, transactions, accounts, categories, locations, events);
    }

    private static string? FindProblem(
        LedgerImportRow row, Dictionary<string, LedgerAccount> accounts, Dictionary<int, LedgerPeriodStatus> periods)
    {
        if (row.Account == "" || (row.Cash == null && row.Credit == null)) return "ImportRowIncomplete";
        if (row.PeriodCode is not { } code || !LedgerRules.IsValidPeriod(code)) return "PeriodInvalid";
        if (periods.GetValueOrDefault(code) == LedgerPeriodStatus.Closed) return "ImportPeriodClosed";
        if (row.Cash is > LedgerRules.MaxAmount or < -LedgerRules.MaxAmount || row.Credit is > LedgerRules.MaxAmount or < -LedgerRules.MaxAmount)
            return "AmountTooLarge";

        var account = accounts[Normalize(row.Account)];
        if (account.CurrencyCode != CurrencyCode || (row.Currency != null && Normalize(row.Currency) != "cop")) return "ImportCurrency";
        return account.Type == LedgerAccountType.Person && (row.Cash ?? 0) != 0 ? "PersonAccountHasNoCash" : null;
    }

    // "0206-01-24" in period 202601 is 2026-01-24. Without a usable month and day: the period's first day.
    private static DateOnly GuessDate(LedgerImportRow row)
    {
        var (year, month) = (row.PeriodCode!.Value / 100, row.PeriodCode.Value % 100);
        return row.Date is { } date && date.Month == month
            ? new DateOnly(year, month, Math.Min(date.Day, DateTime.DaysInMonth(year, month)))
            : new DateOnly(year, month, 1);
    }

    private List<LedgerImportRow> ReadRows(Stream file)
    {
        List<SpreadsheetRow> sheet;
        try
        {
            sheet = SpreadsheetReader.Read(file);
        }
        catch (InvalidDataException)
        {
            throw Error("ImportFileInvalid");
        }

        var titles = sheet.Count == 0 ? [] : sheet[0].Cells.GroupBy(c => Normalize(c.Value)).ToDictionary(g => g.Key, g => g.First().Key);
        var letters = Columns.Where(c => c.Value.Any(titles.ContainsKey)).ToDictionary(c => c.Key, c => titles[c.Value.First(titles.ContainsKey)]);
        var missing = RequiredColumns.Where(c => !letters.ContainsKey(c)).Select(c => Columns[c][0]).ToList();
        if (missing.Count > 0) throw Error("ImportColumnsMissing", string.Join(", ", missing));

        return sheet.Skip(1).Select(row =>
        {
            string? Cell(string column) => letters.TryGetValue(column, out var letter) ? row.Cells.GetValueOrDefault(letter) : null;
            return new LedgerImportRow(row.Number, Cell("account") ?? "",
                int.TryParse(Cell("period"), NumberStyles.None, CultureInfo.InvariantCulture, out var code) ? code : null,
                Cell("actor"), Cell("target"), Cell("category"), Cell("place"), Cell("description"),
                ReadDate(Cell("date")), Cell("date") ?? "", ReadAmount(Cell("cash")), ReadAmount(Cell("credit")),
                Normalize(Cell("status")) is "cerrado" or "closed", Cell("comments"), Cell("currency"));
        }).ToList();
    }

    private static DateOnly? ReadDate(string? text)
    {
        // Excel stores a date as the number of days since 1899-12-30.
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var days))
            return days is > 0 and < 2_900_000 ? DateOnly.FromDateTime(new DateTime(1899, 12, 30).AddDays(days)) : null;
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    // Some cells are the result of a division (58266.666...), so amounts are rounded to cents.
    private static long? ReadAmount(string? text) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && Math.Abs(value) < 1_000_000_000_000_000m
            ? (long)Math.Round(value * CurrencyScale, MidpointRounding.AwayFromZero)
            : null;

    private async Task<Dictionary<string, T>> GetCatalogAsync<T>(IEnumerable<string?> names) where T : LedgerCatalogItem, new()
    {
        var items = new Dictionary<string, T>();
        foreach (var item in await Context.Set<T>().ToListAsync()) items.TryAdd(Normalize(item.Name), item);
        foreach (var group in names.OfType<string>().GroupBy(Normalize))
            items.TryAdd(group.Key, new T { Id = Guid.CreateVersion7(), Name = Cut(UsualSpelling(group), 100) });
        return items;
    }

    // Not tracked by the context yet: they are only added when a transaction uses them.
    private List<string> NewNames<T>(Dictionary<string, T> items) where T : LedgerCatalogItem =>
        items.Values.Where(i => Context.Entry(i).State == EntityState.Detached).Select(i => i.Name).Order(StringComparer.Ordinal).ToList();

    private async Task<Dictionary<string, Person>> GetPeopleAsync(IReadOnlyList<LedgerImportActorChoice> choices)
    {
        var people = new Dictionary<string, Person>();
        foreach (var choice in choices)
        {
            if (choice.PersonId is { } id)
                people[Normalize(choice.Name)] = await Context.Persons.FindAsync(id) ?? throw Error("PersonNotFound");
            else if (choice.CreatePerson)
                people[Normalize(choice.Name)] = new Person { FirstName = RequireText(choice.Name, "NameRequired"), LastName = "" };
        }
        return people;
    }

    // A single row that names another account keeps that name, since no second entry shows it.
    private string? CommentsOf(LedgerImportTransaction planned)
    {
        var parts = planned.Rows.Select(r => r.Comments).OfType<string>().Distinct().ToList();
        if (planned.Rows is [{ Target: { } target } row] && Normalize(target) != Normalize(row.Account))
            parts.Add(Error("ImportOtherAccount", target).Message);
        return parts.Count == 0 ? null : Cut(string.Join("\n", parts), 2000);
    }

    private static string UsualSpelling(IEnumerable<string> names) =>
        names.GroupBy(n => n).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key;

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];
}
