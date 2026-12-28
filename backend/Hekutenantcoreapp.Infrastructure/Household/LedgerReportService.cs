using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hekutenantcoreapp.Infrastructure.Household;

// Confirmed transactions only, like the balances.
public class LedgerReportService(
    HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer, ILedgerAccountService accounts)
    : HouseholdServiceBase(context, localizer), ILedgerReportService
{
    public async Task<LedgerReportResult> GetSummaryAsync(LedgerReportQuery query)
    {
        var entries = Context.Set<LedgerEntry>().AsNoTracking().Where(e => e.Transaction!.Status == LedgerTransactionStatus.Confirmed);
        if (query.FromPeriod is { } from) entries = entries.Where(e => e.Transaction!.PeriodCode >= from);
        if (query.ToPeriod is { } to) entries = entries.Where(e => e.Transaction!.PeriodCode <= to);
        if (query.AccountId is { } accountId) entries = entries.Where(e => e.AccountId == accountId);
        if (query.CategoryId is { } categoryId) entries = entries.Where(e => e.Transaction!.CategoryId == categoryId);
        if (query.LocationId is { } locationId) entries = entries.Where(e => e.Transaction!.LocationId == locationId);
        if (query.EventId is { } eventId) entries = entries.Where(e => e.Transaction!.EventId == eventId);
        if (query.ActorPersonId is { } actorId) entries = entries.Where(e => e.Transaction!.ActorPersonId == actorId);

        var rows = await WithGroup(entries, query.GroupBy)
            .GroupBy(r => new { r.Id, r.Number, r.Name, r.PeriodCode, r.Type, r.CurrencyCode })
            .Select(g => new Row
            {
                Id = g.Key.Id, Number = g.Key.Number, Name = g.Key.Name, PeriodCode = g.Key.PeriodCode,
                Type = g.Key.Type, CurrencyCode = g.Key.CurrencyCode, Cash = g.Sum(r => r.Cash)
            })
            .ToListAsync();

        var transactions = Context.Set<LedgerTransaction>();
        return new LedgerReportResult(
            await transactions.MinAsync(t => (int?)t.PeriodCode),
            await transactions.MaxAsync(t => (int?)t.PeriodCode),
            rows.GroupBy(r => r.CurrencyCode).OrderBy(g => g.Key).Select(g => ToCurrency(g.Key, g.ToList())).ToList());
    }

    public async Task<IReadOnlyList<LedgerDebtResult>> GetDebtsAsync()
    {
        var all = (await accounts.GetAllAsync()).ToDictionary(a => a.Id);
        var loans = await Context.Set<LedgerEntry>().AsNoTracking()
            .Where(e => e.Position == 0 && e.Credit != 0 && e.Transaction!.Status == LedgerTransactionStatus.Confirmed)
            .SelectMany(e => e.Transaction!.Entries.Where(o => o.Position == 1), (e, o) => new { e.AccountId, Other = o.AccountId, e.Credit })
            .GroupBy(l => new { l.AccountId, l.Other })
            .Select(g => new { g.Key.AccountId, g.Key.Other, Credit = g.Sum(l => l.Credit) })
            .ToListAsync();

        // Both sides of a loan are always in the same currency.
        return all.Values.GroupBy(a => a.CurrencyCode).OrderBy(g => g.Key)
            .SelectMany(g => LedgerDebts.Find(
                    g.ToDictionary(a => a.Id, a => a.Credit),
                    loans.Where(l => all[l.AccountId].CurrencyCode == g.Key).Select(l => (l.AccountId, l.Other, l.Credit)))
                .Select(d => new LedgerDebtResult(g.Key, NameOf(d.Debtor), NameOf(d.Creditor), d.Amount)))
            .ToList();

        string? NameOf(Guid? id) => id is { } known ? all[known].Name : null;
    }

    private static LedgerReportCurrencyResult ToCurrency(string currencyCode, List<Row> rows)
    {
        var groups = rows
            .GroupBy(r => (Id: r.Id?.ToString() ?? r.Number?.ToString(), r.Name))
            .Select(g => new LedgerReportGroupResult(g.Key.Id, g.Key.Name, Add(g)))
            .Where(g => g.Amounts is not (0, 0, 0))
            .OrderBy(g => g.Id == null).ThenByDescending(g => g.Amounts.Expense).ThenByDescending(g => g.Amounts.Income).ThenBy(g => g.Name)
            .ToList();
        var periods = rows.GroupBy(r => r.PeriodCode).OrderBy(g => g.Key)
            .Select(g => new LedgerReportPeriodResult(g.Key, Add(g))).ToList();
        return new LedgerReportCurrencyResult(currencyCode, Add(rows), groups, periods);
    }

    private static LedgerReportAmounts Add(IEnumerable<Row> rows)
    {
        var (income, expense, other) = (0L, 0L, 0L);
        foreach (var row in rows)
        {
            if (row.Type == LedgerTransactionType.Income) income += row.Cash;
            else if (row.Type == LedgerTransactionType.Expense) expense -= row.Cash;
            else other += row.Cash;
        }
        return new LedgerReportAmounts(income, expense, other);
    }

    // Spelled out one by one, nulls included, because the database has to understand each of them.
    private static IQueryable<Row> WithGroup(IQueryable<LedgerEntry> entries, LedgerReportGroup group) => group switch
    {
        LedgerReportGroup.Category => entries.Select(e => new Row
        {
            Id = e.Transaction!.CategoryId, Number = null, Name = e.Transaction.Category!.Name,
            PeriodCode = e.Transaction.PeriodCode, Type = e.Transaction.Type, CurrencyCode = e.Account!.CurrencyCode, Cash = e.Cash
        }),
        LedgerReportGroup.Event => entries.Select(e => new Row
        {
            Id = e.Transaction!.EventId, Number = null, Name = e.Transaction.Event!.Name,
            PeriodCode = e.Transaction.PeriodCode, Type = e.Transaction.Type, CurrencyCode = e.Account!.CurrencyCode, Cash = e.Cash
        }),
        LedgerReportGroup.Location => entries.Select(e => new Row
        {
            Id = e.Transaction!.LocationId, Number = null, Name = e.Transaction.Location!.Name,
            PeriodCode = e.Transaction.PeriodCode, Type = e.Transaction.Type, CurrencyCode = e.Account!.CurrencyCode, Cash = e.Cash
        }),
        LedgerReportGroup.Actor => entries.Select(e => new Row
        {
            Id = null, Number = e.Transaction!.ActorPersonId,
            Name = e.Transaction.ActorPersonId == null ? null : (e.Transaction.ActorPerson!.FirstName + " " + e.Transaction.ActorPerson.LastName).Trim(),
            PeriodCode = e.Transaction.PeriodCode, Type = e.Transaction.Type, CurrencyCode = e.Account!.CurrencyCode, Cash = e.Cash
        }),
        LedgerReportGroup.Account => entries.Select(e => new Row
        {
            Id = e.AccountId, Number = null, Name = e.Account!.Name,
            PeriodCode = e.Transaction!.PeriodCode, Type = e.Transaction.Type, CurrencyCode = e.Account.CurrencyCode, Cash = e.Cash
        }),
        LedgerReportGroup.Period => entries.Select(e => new Row
        {
            Id = null, Number = e.Transaction!.PeriodCode, Name = null,
            PeriodCode = e.Transaction.PeriodCode, Type = e.Transaction.Type, CurrencyCode = e.Account!.CurrencyCode, Cash = e.Cash
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(group), group, null)
    };

    private sealed class Row
    {
        public Guid? Id { get; init; }
        public int? Number { get; init; }
        public string? Name { get; init; }
        public int PeriodCode { get; init; }
        public LedgerTransactionType Type { get; init; }
        public string CurrencyCode { get; init; } = string.Empty;
        public long Cash { get; init; }
    }
}
