using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hekutenantcoreapp.Infrastructure.Household;

public abstract class HouseholdServiceBase(HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer)
{
    protected HekutenantcoreappDbContext Context { get; } = context;

    protected UserMessageException Error(string key, params object[] args) => new LedgerRuleException(key, localizer[key, args]);

    private LedgerConflictException Conflict() => new(localizer["Conflict"]);

    // True when this exact record was already created: a phone that got no answer sends it again.
    protected async Task<bool> WasAlreadyCreatedAsync<T>(Guid? id) where T : HouseholdEntity
    {
        if (id is null) return false;

        var existing = await Context.Set<T>().IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AsNoTracking().FirstOrDefaultAsync(e => e.Id == id);
        if (existing is { IsDeleted: true }) throw Conflict();
        return existing != null;
    }

    protected static Guid NewId(Guid? requested) =>
        requested is { } id && id != Guid.Empty ? id : Guid.CreateVersion7();

    protected async Task<T> GetForChangeAsync<T>(Guid id, int version) where T : HouseholdEntity
    {
        var record = await Context.Set<T>().FirstOrDefaultAsync(e => e.Id == id) ?? throw Error("NotFound");
        return record.Version == version ? record : throw Conflict();
    }

    protected static void MarkDeleted(HouseholdEntity record)
    {
        record.IsDeleted = true;
        record.DeletedAt = DateTime.UtcNow;
    }

    // Every change to the ledger is saved here, so each one gets its number.
    protected async Task SaveAsync()
    {
        await using var transaction = Context.Database.IsRelational() ? await Context.Database.BeginTransactionAsync() : null;
        await NumberChangesAsync();
        try
        {
            await Context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone saved between our read and our write.
            throw Conflict();
        }
        if (transaction != null) await transaction.CommitAsync();
    }

    // Transactions go last, so a phone usually knows the accounts and lists they mention.
    private async Task NumberChangesAsync()
    {
        var changed = Context.ChangeTracker.Entries<IHouseholdChange>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Select(e => e.Entity).OrderBy(e => e is LedgerTransaction).ToList();
        if (changed.Count == 0) return;

        var number = await TakeChangeNumbersAsync(changed.Count) - changed.Count;
        foreach (var record in changed) record.ChangeNumber = ++number;
    }

    // Returns the last of the numbers taken. The row of the household stays locked until the save ends.
    private async Task<long> TakeChangeNumbersAsync(int count)
    {
        var tenantId = Context.CurrentTenantId;
        if (tenantId == 0) throw new InvalidOperationException("Cannot save ledger changes without a resolvable tenant context.");

        if (Context.Database.IsRelational())
            return (await Context.Database.SqlQuery<long>($"""
                INSERT INTO ledger_change_counters AS c (tenant_id, last_number) VALUES ({tenantId}, {count})
                ON CONFLICT (tenant_id) DO UPDATE SET last_number = c.last_number + EXCLUDED.last_number
                RETURNING last_number AS "Value"
                """).ToListAsync()).Single();

        // The in-memory database of the tests understands no SQL.
        var counter = await Context.Set<LedgerChangeCounter>().FirstOrDefaultAsync();
        if (counter == null) Context.Add(counter = new LedgerChangeCounter { TenantId = tenantId });
        return counter.LastNumber += count;
    }

    protected async Task<IReadOnlyList<CurrencyResult>> GetCurrenciesAsync() =>
        await Context.Set<Currency>().OrderBy(c => c.Code).Select(c => new CurrencyResult(c.Code, c.DecimalDigits)).ToListAsync();

    protected async Task<IReadOnlyList<LedgerActorResult>> GetActorsAsync() =>
        await Context.Persons.OrderBy(p => p.FirstName).ThenBy(p => p.LastName)
            .Select(p => new LedgerActorResult(p.Id, (p.FirstName + " " + p.LastName).Trim())).ToListAsync();

    protected Task<int?> GetPersonIdAsync(string userId) =>
        Context.Persons.Where(p => p.UserId == userId).Select(p => (int?)p.Id).FirstOrDefaultAsync();

    protected string RequireText(string? text, string errorKey) =>
        string.IsNullOrWhiteSpace(text) ? throw Error(errorKey) : text.Trim();
}
