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

public class LedgerPeriodService(HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer)
    : HouseholdServiceBase(context, localizer), ILedgerPeriodService
{
    // Newest first. Income and expense count confirmed transactions only, like the balances;
    // money moved between accounts is neither.
    public async Task<IReadOnlyList<LedgerPeriodResult>> GetAllAsync()
    {
        var rows = await Context.Set<LedgerPeriod>().AsNoTracking().ToDictionaryAsync(p => p.Code);

        var counts = await Context.Set<LedgerTransaction>()
            .GroupBy(t => t.PeriodCode)
            .Select(g => new { Code = g.Key, Total = g.Count(), Pending = g.Count(t => t.Status == LedgerTransactionStatus.Pending) })
            .ToDictionaryAsync(g => g.Code);

        var sums = await Context.Set<LedgerEntry>()
            .Where(e => e.Transaction!.Status == LedgerTransactionStatus.Confirmed &&
                (e.Transaction.Type == LedgerTransactionType.Income || e.Transaction.Type == LedgerTransactionType.Expense))
            .GroupBy(e => new { e.Transaction!.PeriodCode, e.Transaction.Type, e.Account!.CurrencyCode })
            .Select(g => new { g.Key.PeriodCode, g.Key.Type, g.Key.CurrencyCode, Cash = g.Sum(e => e.Cash) })
            .ToListAsync();

        return rows.Keys.Union(counts.Keys).OrderDescending().Select(code =>
        {
            var row = rows.GetValueOrDefault(code);
            var count = counts.GetValueOrDefault(code);
            var totals = sums.Where(s => s.PeriodCode == code)
                .GroupBy(s => s.CurrencyCode)
                .OrderBy(g => g.Key)
                .Select(g => new LedgerPeriodTotalResult(g.Key,
                    g.Where(s => s.Type == LedgerTransactionType.Income).Sum(s => s.Cash),
                    -g.Where(s => s.Type == LedgerTransactionType.Expense).Sum(s => s.Cash)))
                .ToList();
            return new LedgerPeriodResult(code, row?.Status ?? LedgerPeriodStatus.Open, row?.ClosedAt,
                count?.Total ?? 0, count?.Pending ?? 0, totals);
        }).ToList();
    }

    public async Task SetStatusAsync(int code, LedgerPeriodStatus status)
    {
        if (!LedgerRules.IsValidPeriod(code)) throw Error("PeriodInvalid");

        var period = await Context.Set<LedgerPeriod>().FirstOrDefaultAsync(p => p.Code == code);
        if ((period?.Status ?? LedgerPeriodStatus.Open) == status) return;

        if (status == LedgerPeriodStatus.Closed && await Context.Set<LedgerTransaction>()
                .AnyAsync(t => t.PeriodCode == code && t.Status == LedgerTransactionStatus.Pending))
            throw Error("PeriodHasPending");

        if (period == null) Context.Add(period = new LedgerPeriod { Code = code, TenantId = Context.CurrentTenantId });
        period.Status = status;
        period.ClosedAt = status == LedgerPeriodStatus.Closed ? DateTime.UtcNow : null;
        await SaveAsync();
    }
}
