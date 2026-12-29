using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hekutenantcoreapp.Infrastructure.Household;

// Keeps the copies on the phones up to date. A phone first sends its own changes and then asks for
// everything after the last change it has. The rules are the ones of the web: the same services.
public class LedgerSyncService(
    HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer, ICategoryLogger categoryLogger,
    ILedgerAccountService accounts, ILedgerCatalogService catalogs, ILedgerTransactionService transactions)
    : HouseholdServiceBase(context, localizer), ILedgerSyncService
{
    private const int MaxPage = 1000;

    public async Task<LedgerSyncChangesResult> GetChangesAsync(long after, int limit, string userId)
    {
        // Read first: what is saved from here on has a higher number and goes in the next answer.
        var last = await GetLastNumberAsync();
        var reset = after > last;
        if (reset || after < 0) after = 0;
        if (after == 0 && await NumberTheRestAsync()) last = await GetLastNumberAsync();
        limit = Math.Clamp(limit, 1, MaxPage);

        async Task<List<T>> Read<T>(Expression<Func<T, object?>>? include = null) where T : class, IHouseholdChange
        {
            var query = Context.Set<T>().IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AsNoTracking()
                .Where(r => r.ChangeNumber > after && r.ChangeNumber <= last);
            if (include != null) query = query.Include(include);
            return await query.OrderBy(r => r.ChangeNumber).Take(limit + 1).ToListAsync();
        }

        var accountRows = await Read<LedgerAccount>();
        var categories = await Read<LedgerCategory>();
        var locations = await Read<LedgerLocation>();
        var events = await Read<LedgerEvent>();
        var periods = await Read<LedgerPeriod>();
        var transactionRows = await Read<LedgerTransaction>(t => t.Entries);

        // No number is used twice, so the page can be cut at any of them.
        var numbers = new IEnumerable<IHouseholdChange>[] { accountRows, categories, locations, events, periods, transactionRows }
            .SelectMany(rows => rows.Select(r => r.ChangeNumber)).Order().Take(limit + 1).ToList();
        var hasMore = numbers.Count > limit;
        if (hasMore) last = numbers[limit - 1];
        IEnumerable<T> Page<T>(List<T> rows) where T : IHouseholdChange => rows.Where(r => r.ChangeNumber <= last);

        return new LedgerSyncChangesResult(last, hasMore, reset,
            await GetCurrenciesAsync(), await GetActorsAsync(), await GetPersonIdAsync(userId),
            Page(accountRows).Select(a => new LedgerSyncAccount(a.Id, a.Version, a.IsDeleted, a.Name, a.Type, a.CurrencyCode, a.PersonId, a.IsActive)).ToList(),
            Page(categories).Select(ToItem).ToList(), Page(locations).Select(ToItem).ToList(), Page(events).Select(ToItem).ToList(),
            Page(periods).Select(p => new LedgerSyncPeriod(p.Code, p.Status)).ToList(),
            Page(transactionRows).Select(ToTransaction).ToList());
    }

    public async Task<IReadOnlyList<LedgerSyncChangeResult>> ApplyAsync(IReadOnlyList<LedgerSyncChange> changes, Func<LedgerPermission, bool> isAllowed)
    {
        var results = new List<LedgerSyncChangeResult>();
        var failed = new HashSet<Guid>();
        foreach (var change in changes)
        {
            // It was made on top of a change that wasn't saved, so its version means nothing: by
            // chance it could match a version saved by someone else and overwrite it unseen.
            var result = failed.Contains(change.Id)
                ? NotApplied(change, LedgerSyncStatus.Rejected, "SyncEarlierChangeFailed", Error("SyncEarlierChangeFailed").Message)
                : await ApplyAsync(change, isAllowed);
            results.Add(result);
            if (result.Status == LedgerSyncStatus.Applied) continue;

            failed.Add(change.Id);
            categoryLogger.Log(LogCategory.Business, LogLevel.Warning,
                $"Ledger sync: {change.Kind} {change.Id} not saved ({result.Status}, {result.Code})");
        }
        return results;
    }

    private async Task<LedgerSyncChangeResult> ApplyAsync(LedgerSyncChange change, Func<LedgerPermission, bool> isAllowed)
    {
        if (FindProblem(change, isAllowed) is { } problem)
            return NotApplied(change, LedgerSyncStatus.Rejected, problem, Error(problem).Message);

        for (var firstTry = true; ; firstTry = false)
        {
            Context.ChangeTracker.Clear();
            var received = await Context.Set<LedgerSyncedChange>().AsNoTracking().FirstOrDefaultAsync(c => c.ChangeId == change.ChangeId);
            if (received != null) return Applied(received.Version);

            try
            {
                // Saved together with the change itself, or not at all.
                Context.Add(new LedgerSyncedChange
                {
                    TenantId = Context.CurrentTenantId,
                    ChangeId = change.ChangeId, RecordId = change.Id, Version = change.Version + 1, ReceivedAt = DateTime.UtcNow
                });
                return Applied(await SaveChangeAsync(change));
            }
            catch (SaveFailedException ex) when (ex.IsDuplicate && firstTry)
            {
                // The same change arrived twice at the same moment: look again.
            }
            catch (SaveFailedException ex) when (ex.IsDuplicate)
            {
                // The id is taken by a record that this phone can't see. Trying again would not help.
                return NotApplied(change, LedgerSyncStatus.Rejected, "SyncChangeInvalid", Error("SyncChangeInvalid").Message);
            }
            catch (LedgerConflictException ex)
            {
                return NotApplied(change, LedgerSyncStatus.Conflict, "Conflict", ex.Message);
            }
            catch (LedgerRuleException ex) when (ex.Code == "NotFound")
            {
                // Two people deleted the same record: both got what they wanted.
                return change.Delete ? Applied(change.Version + 1) : NotApplied(change, LedgerSyncStatus.Conflict, ex.Code, ex.Message);
            }
            catch (LedgerRuleException ex)
            {
                return NotApplied(change, LedgerSyncStatus.Rejected, ex.Code, ex.Message);
            }
            finally
            {
                Context.ChangeTracker.Clear();
            }
        }

        LedgerSyncChangeResult Applied(int version) => new(change.ChangeId, change.Id, LedgerSyncStatus.Applied, version, null, null);
    }

    private static string? FindProblem(LedgerSyncChange change, Func<LedgerPermission, bool> isAllowed)
    {
        object? data = change.Kind switch
        {
            LedgerSyncKind.Transaction => change.Transaction,
            LedgerSyncKind.Account => change.Account,
            _ => change.Item
        };
        if (change.ChangeId == Guid.Empty || change.Id == Guid.Empty || change.Version < 0 || (change.Delete ? change.Version == 0 : data == null))
            return "SyncChangeInvalid";
        // Checked here and not by the controller, which would refuse the whole request for one long text.
        if (!change.Delete && !Validator.TryValidateObject(data!, new ValidationContext(data!), null, validateAllProperties: true))
            return "SyncChangeInvalid";

        var needed = change.Kind != LedgerSyncKind.Transaction ? LedgerPermission.ManageSetup
            : change.Delete ? LedgerPermission.Delete
            : change.Version == 0 ? LedgerPermission.Create
            : LedgerPermission.Update;
        return isAllowed(needed) ? null : "SyncNotAllowed";
    }

    // Returns the new version.
    private async Task<int> SaveChangeAsync(LedgerSyncChange change)
    {
        var (id, version) = (change.Id, change.Version);
        switch (change.Kind)
        {
            case LedgerSyncKind.Transaction when change.Delete:
                await transactions.DeleteAsync(id, version);
                return version + 1;
            case LedgerSyncKind.Transaction:
                (change.Transaction!.Id, change.Transaction.Version) = (id, version);
                return (version == 0 ? await transactions.CreateAsync(change.Transaction) : await transactions.UpdateAsync(id, change.Transaction)).Version;

            case LedgerSyncKind.Account when change.Delete:
                await accounts.DeleteAsync(id, version);
                return version + 1;
            case LedgerSyncKind.Account:
                (change.Account!.Id, change.Account.Version) = (id, version);
                return (version == 0 ? await accounts.CreateAsync(change.Account) : await accounts.UpdateAsync(id, change.Account)).Version;
        }

        var catalog = change.Kind switch
        {
            LedgerSyncKind.Category => LedgerCatalog.Categories,
            LedgerSyncKind.Location => LedgerCatalog.Locations,
            LedgerSyncKind.Event => LedgerCatalog.Events,
            _ => throw Error("SyncChangeInvalid")
        };
        if (change.Delete)
        {
            await catalogs.DeleteAsync(catalog, id, version);
            return version + 1;
        }
        (change.Item!.Id, change.Item.Version) = (id, version);
        return (version == 0 ? await catalogs.CreateAsync(catalog, change.Item) : await catalogs.UpdateAsync(catalog, id, change.Item)).Version;
    }

    private Task<long> GetLastNumberAsync() => Context.Set<LedgerChangeCounter>().AsNoTracking().Select(c => c.LastNumber).FirstOrDefaultAsync();

    // Records saved by the previous version of the app while this one was being installed have no
    // number yet. Checked only when a phone starts from the beginning.
    private async Task<bool> NumberTheRestAsync()
    {
        async Task<bool> Mark<T>() where T : class, IHouseholdChange
        {
            var rows = await Context.Set<T>().IgnoreQueryFilters([QueryFilterNames.SoftDelete]).Where(r => r.ChangeNumber == 0).ToListAsync();
            foreach (var row in rows) Context.Entry(row).State = EntityState.Modified;
            return rows.Count > 0;
        }

        var found = await Mark<LedgerAccount>() | await Mark<LedgerCategory>() | await Mark<LedgerLocation>() |
            await Mark<LedgerEvent>() | await Mark<LedgerPeriod>() | await Mark<LedgerTransaction>();
        if (found) await SaveAsync();
        Context.ChangeTracker.Clear();
        return found;
    }

    private static LedgerSyncChangeResult NotApplied(LedgerSyncChange change, LedgerSyncStatus status, string code, string message) =>
        new(change.ChangeId, change.Id, status, null, code, message);

    private static LedgerSyncCatalogItem ToItem(LedgerCatalogItem item) => new(item.Id, item.Version, item.IsDeleted, item.Name, item.IsActive);

    private static LedgerSyncTransaction ToTransaction(LedgerTransaction t)
    {
        var entries = t.Entries.OrderBy(e => e.Position).ToList();
        var (amount, credit) = LedgerRules.ReadAmounts(t.Type, entries[0]);
        return new LedgerSyncTransaction(t.Id, t.Version, t.IsDeleted, t.Type, t.Status, t.Date, t.PeriodCode, amount, credit,
            t.Description, t.Comments, t.ActorPersonId, t.CategoryId, t.LocationId, t.EventId, t.CreatedAt,
            entries.Select(e => new LedgerSyncEntry(e.AccountId, e.Cash, e.Credit)).ToList());
    }
}
