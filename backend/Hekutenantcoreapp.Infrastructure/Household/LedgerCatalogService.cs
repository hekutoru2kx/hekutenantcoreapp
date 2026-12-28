using System.Linq.Expressions;
using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hekutenantcoreapp.Infrastructure.Household;

public class LedgerCatalogService(HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer)
    : HouseholdServiceBase(context, localizer), ILedgerCatalogService
{
    public Task<IReadOnlyList<LedgerCatalogItemResult>> GetAllAsync(LedgerCatalog catalog) => catalog switch
    {
        LedgerCatalog.Categories => GetAllAsync<LedgerCategory>(),
        LedgerCatalog.Locations => GetAllAsync<LedgerLocation>(),
        LedgerCatalog.Events => GetAllAsync<LedgerEvent>(),
        _ => throw Error("NotFound")
    };

    public Task<LedgerCatalogItemResult> CreateAsync(LedgerCatalog catalog, SaveLedgerCatalogItemRequest request) => catalog switch
    {
        LedgerCatalog.Categories => CreateAsync<LedgerCategory>(request),
        LedgerCatalog.Locations => CreateAsync<LedgerLocation>(request),
        LedgerCatalog.Events => CreateAsync<LedgerEvent>(request),
        _ => throw Error("NotFound")
    };

    public Task<LedgerCatalogItemResult> UpdateAsync(LedgerCatalog catalog, Guid id, SaveLedgerCatalogItemRequest request) => catalog switch
    {
        LedgerCatalog.Categories => UpdateAsync<LedgerCategory>(id, request),
        LedgerCatalog.Locations => UpdateAsync<LedgerLocation>(id, request),
        LedgerCatalog.Events => UpdateAsync<LedgerEvent>(id, request),
        _ => throw Error("NotFound")
    };

    public Task DeleteAsync(LedgerCatalog catalog, Guid id, int version) => catalog switch
    {
        LedgerCatalog.Categories => DeleteAsync<LedgerCategory>(id, version, t => t.CategoryId == id),
        LedgerCatalog.Locations => DeleteAsync<LedgerLocation>(id, version, t => t.LocationId == id),
        LedgerCatalog.Events => DeleteAsync<LedgerEvent>(id, version, t => t.EventId == id),
        _ => throw Error("NotFound")
    };

    private async Task<IReadOnlyList<LedgerCatalogItemResult>> GetAllAsync<T>() where T : LedgerCatalogItem =>
        (await Context.Set<T>().AsNoTracking().OrderBy(c => c.Name).ToListAsync()).Select(ToResult).ToList();

    private async Task<LedgerCatalogItemResult> CreateAsync<T>(SaveLedgerCatalogItemRequest request) where T : LedgerCatalogItem, new()
    {
        if (await WasAlreadyCreatedAsync<T>(request.Id))
            return ToResult(await Context.Set<T>().AsNoTracking().SingleAsync(c => c.Id == request.Id));

        var item = new T { Id = NewId(request.Id) };
        await ApplyAsync(item, request);
        Context.Add(item);
        await SaveAsync();
        return ToResult(item);
    }

    private async Task<LedgerCatalogItemResult> UpdateAsync<T>(Guid id, SaveLedgerCatalogItemRequest request) where T : LedgerCatalogItem
    {
        var item = await GetForChangeAsync<T>(id, request.Version);
        await ApplyAsync(item, request);
        await SaveAsync();
        return ToResult(item);
    }

    private async Task DeleteAsync<T>(Guid id, int version, Expression<Func<LedgerTransaction, bool>> usesItem) where T : LedgerCatalogItem
    {
        var item = await GetForChangeAsync<T>(id, version);
        if (await Context.Set<LedgerTransaction>().AnyAsync(usesItem)) throw Error("InUse");

        MarkDeleted(item);
        await SaveAsync();
    }

    private async Task ApplyAsync<T>(T item, SaveLedgerCatalogItemRequest request) where T : LedgerCatalogItem
    {
        var name = RequireText(request.Name, "NameRequired");
        if (await Context.Set<T>().AnyAsync(c => c.Id != item.Id && c.Name.ToLower() == name.ToLower()))
            throw Error("NameTaken", name);

        item.Name = name;
        item.IsActive = request.IsActive;
    }

    private static LedgerCatalogItemResult ToResult(LedgerCatalogItem item) => new(item.Id, item.Version, item.Name, item.IsActive);
}
