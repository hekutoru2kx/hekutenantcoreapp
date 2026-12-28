using System.Linq.Expressions;
using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Domain.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hekutenantcoreapp.Infrastructure.Household;

public class LedgerTransactionService(
    HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer,
    ILedgerAccountService accounts, ILedgerCatalogService catalogs)
    : HouseholdServiceBase(context, localizer), ILedgerTransactionService
{
    public async Task<LedgerOptionsResult> GetOptionsAsync(string userId) => new(
        await Context.Set<Currency>().OrderBy(c => c.Code).Select(c => new CurrencyResult(c.Code, c.DecimalDigits)).ToListAsync(),
        await accounts.GetAllAsync(),
        await catalogs.GetAllAsync(LedgerCatalog.Categories),
        await catalogs.GetAllAsync(LedgerCatalog.Locations),
        await catalogs.GetAllAsync(LedgerCatalog.Events),
        await Context.Persons.OrderBy(p => p.FirstName).ThenBy(p => p.LastName)
            .Select(p => new LedgerActorResult(p.Id, (p.FirstName + " " + p.LastName).Trim())).ToListAsync(),
        await Context.Persons.Where(p => p.UserId == userId).Select(p => (int?)p.Id).FirstOrDefaultAsync(),
        await Context.Set<LedgerPeriod>().Where(p => p.Status == LedgerPeriodStatus.Closed).Select(p => p.Code).ToListAsync());

    public async Task<PagedResult<LedgerTransactionResult>> GetPageAsync(LedgerTransactionQuery query)
    {
        var transactions = Context.Set<LedgerTransaction>().AsNoTracking();

        // Each word must appear somewhere, in any order.
        foreach (var word in (query.Search ?? "").ToLower().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            transactions = transactions.Where(t =>
                t.Description.ToLower().Contains(word) || (t.Comments != null && t.Comments.ToLower().Contains(word)));

        if (query.AccountId is { } accountId) transactions = transactions.Where(t => t.Entries.Any(e => e.AccountId == accountId));
        if (query.PeriodCode is { } periodCode) transactions = transactions.Where(t => t.PeriodCode == periodCode);
        if (query.FromPeriod is { } from) transactions = transactions.Where(t => t.PeriodCode >= from);
        if (query.ToPeriod is { } to) transactions = transactions.Where(t => t.PeriodCode <= to);
        if (query.Type is { } type) transactions = transactions.Where(t => t.Type == type);
        if (query.Status is { } status) transactions = transactions.Where(t => t.Status == status);
        if (query.ActorPersonId is { } actorId) transactions = transactions.Where(t => t.ActorPersonId == actorId);
        if (query.CategoryId is { } categoryId) transactions = transactions.Where(t => t.CategoryId == categoryId);
        if (query.LocationId is { } locationId) transactions = transactions.Where(t => t.LocationId == locationId);
        if (query.EventId is { } eventId) transactions = transactions.Where(t => t.EventId == eventId);

        var totalCount = await transactions.CountAsync();
        var descending = query.SortDirection == "desc";
        var sorted = query.SortBy?.ToLower() switch
        {
            "description" => Sort(transactions, t => t.Description, descending),
            "period" => Sort(transactions, t => t.PeriodCode, descending),
            "category" => Sort(transactions, t => t.Category!.Name, descending),
            _ => Sort(transactions, t => t.Date, descending)
        };
        // Same day: in the order they were written down.
        sorted = descending ? sorted.ThenByDescending(t => t.CreatedAt) : sorted.ThenBy(t => t.CreatedAt);

        var page = await WithDetails(sorted.ThenByUniqueKey(t => t.Id, query.SortDirection))
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync();
        var closed = await GetClosedAsync(page.Select(t => t.PeriodCode));

        return new PagedResult<LedgerTransactionResult>
        {
            Items = page.Select(t => ToResult(t, closed.Contains(t.PeriodCode))).ToList(),
            TotalCount = totalCount,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    public async Task<LedgerTransactionResult?> GetByIdAsync(Guid id)
    {
        var transaction = await WithDetails(Context.Set<LedgerTransaction>().AsNoTracking()).FirstOrDefaultAsync(t => t.Id == id);
        return transaction == null
            ? null
            : ToResult(transaction, (await GetClosedAsync([transaction.PeriodCode])).Count > 0);
    }

    public async Task<LedgerTransactionResult> CreateAsync(SaveLedgerTransactionRequest request)
    {
        if (await WasAlreadyCreatedAsync<LedgerTransaction>(request.Id)) return (await GetByIdAsync(request.Id!.Value))!;

        var transaction = new LedgerTransaction { Id = NewId(request.Id) };
        transaction.Entries = await ApplyAsync(transaction, request);
        Context.Add(transaction);
        await SaveAsync();
        return (await GetByIdAsync(transaction.Id))!;
    }

    public async Task<LedgerTransactionResult> UpdateAsync(Guid id, SaveLedgerTransactionRequest request)
    {
        var transaction = await GetForChangeAsync<LedgerTransaction>(id, request.Version);
        await RequireOpenPeriodAsync(transaction.PeriodCode);
        await Context.Entry(transaction).Collection(t => t.Entries).LoadAsync();

        UpdateEntries(transaction, await ApplyAsync(transaction, request));
        // The version must go up even when only the amounts (stored in the entries) changed.
        Context.Entry(transaction).State = EntityState.Modified;
        await SaveAsync();
        return (await GetByIdAsync(id))!;
    }

    public async Task DeleteAsync(Guid id, int version)
    {
        var transaction = await GetForChangeAsync<LedgerTransaction>(id, version);
        await RequireOpenPeriodAsync(transaction.PeriodCode);

        MarkDeleted(transaction);
        await SaveAsync();
    }

    // Changes the entries in place: an imported entry keeps its id, which is how a later import
    // of the same spreadsheet knows that the row is already here.
    private void UpdateEntries(LedgerTransaction transaction, List<LedgerEntry> wanted)
    {
        foreach (var entry in transaction.Entries.ToList())
        {
            var change = wanted.FirstOrDefault(w => w.Position == entry.Position);
            if (change == null) Context.Remove(entry);
            else (entry.AccountId, entry.Cash, entry.Credit) = (change.AccountId, change.Cash, change.Credit);
        }

        foreach (var added in wanted.Where(w => transaction.Entries.All(e => e.Position != w.Position)).ToList())
        {
            added.TransactionId = transaction.Id;
            Context.Add(added);
        }
    }

    private async Task<List<LedgerEntry>> ApplyAsync(LedgerTransaction transaction, SaveLedgerTransactionRequest request)
    {
        if (!LedgerRules.IsValidDate(request.Date)) throw Error("DateInvalid");
        if (!LedgerRules.IsValidPeriod(request.PeriodCode)) throw Error("PeriodInvalid");
        await RequireOpenPeriodAsync(request.PeriodCode);

        var description = RequireText(request.Description, "DescriptionRequired");
        if (LedgerRules.NeedsCategory(request.Type) && request.CategoryId == null) throw Error("CategoryRequired");

        var usedAccounts = transaction.Entries.Select(e => e.AccountId).ToList();
        var source = await GetAccountAsync(request.AccountId, usedAccounts);
        var target = LedgerRules.NeedsTarget(request.Type) && request.TargetAccountId is { } targetId
            ? await GetAccountAsync(targetId, usedAccounts)
            : null;
        if (LedgerRules.FindProblem(request.Type, source, target, request.Amount, request.Credit) is { } problem)
            throw Error(problem);

        await RequireCatalogItemAsync<LedgerCategory>(request.CategoryId, transaction.CategoryId);
        await RequireCatalogItemAsync<LedgerLocation>(request.LocationId, transaction.LocationId);
        await RequireCatalogItemAsync<LedgerEvent>(request.EventId, transaction.EventId);
        if (request.ActorPersonId is { } actorId && !await Context.Persons.AnyAsync(p => p.Id == actorId))
            throw Error("PersonNotFound");

        transaction.Type = request.Type;
        transaction.Status = request.Status;
        transaction.Date = request.Date;
        transaction.PeriodCode = request.PeriodCode;
        transaction.Description = description;
        transaction.Comments = string.IsNullOrWhiteSpace(request.Comments) ? null : request.Comments.Trim();
        transaction.ActorPersonId = request.ActorPersonId;
        transaction.CategoryId = request.CategoryId;
        transaction.LocationId = request.LocationId;
        transaction.EventId = request.EventId;
        return LedgerRules.CreateEntries(request.Type, source, target, request.Amount, request.Credit);
    }

    // A deactivated account or list item stays valid on the transactions that already use it.
    private async Task<LedgerAccount> GetAccountAsync(Guid id, List<Guid> alreadyUsed)
    {
        var account = await Context.Set<LedgerAccount>().AsNoTracking().FirstOrDefaultAsync(a => a.Id == id)
            ?? throw Error("AccountNotFound");
        return account.IsActive || alreadyUsed.Contains(id) ? account : throw Error("AccountInactive", account.Name);
    }

    private async Task RequireCatalogItemAsync<T>(Guid? id, Guid? current) where T : LedgerCatalogItem
    {
        if (id == null || id == current) return;
        if (!await Context.Set<T>().AnyAsync(c => c.Id == id && c.IsActive)) throw Error("CatalogItemNotAvailable");
    }

    private async Task RequireOpenPeriodAsync(int code)
    {
        if ((await GetClosedAsync([code])).Count > 0) throw Error("PeriodClosed", $"{code / 100}-{code % 100:00}");
    }

    private async Task<HashSet<int>> GetClosedAsync(IEnumerable<int> codes)
    {
        var wanted = codes.Distinct().ToList();
        return await Context.Set<LedgerPeriod>()
            .Where(p => wanted.Contains(p.Code) && p.Status == LedgerPeriodStatus.Closed)
            .Select(p => p.Code).ToHashSetAsync();
    }

    private static IOrderedQueryable<LedgerTransaction> Sort<TKey>(
        IQueryable<LedgerTransaction> query, Expression<Func<LedgerTransaction, TKey>> key, bool descending) =>
        descending ? query.OrderByDescending(key) : query.OrderBy(key);

    private static IQueryable<LedgerTransaction> WithDetails(IQueryable<LedgerTransaction> query) => query
        .Include(t => t.Entries).ThenInclude(e => e.Account)
        .Include(t => t.Category).Include(t => t.Location).Include(t => t.Event).Include(t => t.ActorPerson);

    private static LedgerTransactionResult ToResult(LedgerTransaction t, bool periodClosed)
    {
        var entries = t.Entries.OrderBy(e => e.Position).ToList();
        var (amount, credit) = LedgerRules.ReadAmounts(t.Type, entries[0]);
        return new LedgerTransactionResult(
            t.Id, t.Version, t.Type, t.Status, t.Date, t.PeriodCode, periodClosed, amount, credit, t.Description, t.Comments,
            t.ActorPersonId, t.ActorPerson == null ? null : $"{t.ActorPerson.FirstName} {t.ActorPerson.LastName}".Trim(),
            t.CategoryId, t.Category?.Name, t.LocationId, t.Location?.Name, t.EventId, t.Event?.Name,
            entries.Select(e => new LedgerEntryResult(e.AccountId, e.Account!.Name, e.Account.CurrencyCode, e.Cash, e.Credit)).ToList());
    }
}
