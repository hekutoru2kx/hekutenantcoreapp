using System.Reflection;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Application.Resources;
using Hekutenantcoreapp.Domain.Common;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Hekutenantcoreapp.Domain.Enums;

namespace Hekutenantcoreapp.Infrastructure.Repositories;

public class TenantRepository : ITenantRepository
{
    private readonly HekutenantcoreappDbContext _context;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly ExportSettings _exportSettings;
    private readonly IConfiguration _configuration;

    // Deleted together with their tenant: who has access. Any other
    // ITenantScoped record is data, and stops the deletion.
    private static readonly Type[] DeletedWithTenant =
    [
        typeof(TenantMembership),
        typeof(UserTenantRole),
    ];

    public TenantRepository(HekutenantcoreappDbContext context, IStringLocalizer<Messages> localizer, ExportSettings exportSettings, IConfiguration configuration)
    {
        _configuration = configuration;
        _context = context;
        _localizer = localizer;
        _exportSettings = exportSettings;
    }

    public async Task<PagedResult<TenantResult>> GetTenantsAsync(TenantListQuery query)
    {
        var tenantsQuery = ApplyFilterAndSort(_context.Tenants.AsQueryable(), query.Search, query.SortBy, query.SortDirection);

        var totalCount = await tenantsQuery.CountAsync();

        var tenants = await tenantsQuery
            .Include(t => t.Country)
            .Include(t => t.State)
            .Include(t => t.City)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();

        return new PagedResult<TenantResult>
        {
            Items = tenants.Select(MapToResult).ToList(),
            TotalCount = totalCount,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    public async Task<IList<TenantResult>> GetAllTenantsAsync(string? search, string? sortBy, string? sortDirection)
    {
        var tenantsQuery = ApplyFilterAndSort(_context.Tenants.AsQueryable(), search, sortBy, sortDirection);

        var totalCount = await tenantsQuery.CountAsync();
        if (!_exportSettings.IsUnlimited && totalCount > _exportSettings.MaxRows)
            throw new UserMessageException(_localizer["ExportTooLarge", _exportSettings.MaxRows!.Value]);

        var tenants = await tenantsQuery
            .Include(t => t.Country)
            .Include(t => t.State)
            .Include(t => t.City)
            .ToListAsync();

        return tenants.Select(MapToResult).ToList();
    }

    private static IQueryable<Tenant> ApplyFilterAndSort(IQueryable<Tenant> tenantsQuery, string? search, string? sortBy, string? sortDirection)
    {
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.ToLower();
            tenantsQuery = tenantsQuery.Where(t => t.Name.ToLower().Contains(term));
        }

        return (sortBy?.ToLower() switch
        {
            "createdat" => sortDirection == "desc"
                ? tenantsQuery.OrderByDescending(t => t.CreatedAt)
                : tenantsQuery.OrderBy(t => t.CreatedAt),
            _ => sortDirection == "desc"
                ? tenantsQuery.OrderByDescending(t => t.Name)
                : tenantsQuery.OrderBy(t => t.Name)
        }).ThenByUniqueKey(x => x.Id, sortDirection);
    }

    public async Task<TenantResult?> GetTenantByIdAsync(int tenantId)
    {
        var tenant = await _context.Tenants
            .Include(t => t.Country)
            .Include(t => t.State)
            .Include(t => t.City)
            .FirstOrDefaultAsync(t => t.Id == tenantId);

        return tenant == null ? null : MapToResult(tenant);
    }

    public async Task<TenantResult> CreateTenantAsync(UpsertTenantRequest request)
    {
        var tenant = MapFromRequest(request);
        _context.Tenants.Add(tenant);
        await _context.SaveChangesAsync();

        return MapToResult(tenant);
    }

    public async Task UpdateTenantAsync(int tenantId, UpsertTenantRequest request)
    {
        var tenant = await _context.Tenants.FindAsync(tenantId)
            ?? throw new UserMessageException(_localizer["TenantNotFound"]);

        UpdateFromRequest(tenant, request);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteTenantAsync(int tenantId)
    {
        var tenant = await _context.Tenants.FindAsync(tenantId)
            ?? throw new UserMessageException(_localizer["TenantNotFound"]);

        if (tenantId == _context.CurrentTenantId)
            throw new UserMessageException(_localizer["TenantDeleteCurrent"]);
        // The one in the configuration would be created again at the next start.
        if (tenant.Name == _configuration["DefaultTenantName"]
            || await _context.MultiTenantSettings.AnyAsync(s => s.DefaultTenantId == tenantId))
            throw new UserMessageException(_localizer["TenantDeleteDefault"]);
        if (tenant.IsActive)
            throw new UserMessageException(_localizer["TenantDeleteActive"]);

        var tenantScoped = _context.Model.GetEntityTypes()
            .Where(t => t.BaseType == null && typeof(ITenantScoped).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .ToList();

        foreach (var type in tenantScoped.Except(DeletedWithTenant))
            if (await RowsOf(type, tenantId).AnyAsync())
                throw new UserMessageException(_localizer["TenantDeleteHasData"]);

        foreach (var type in DeletedWithTenant)
            _context.RemoveRange(await RowsOf(type, tenantId).ToListAsync());

        foreach (var user in await _context.Users.Where(u => u.DefaultTenantId == tenantId).ToListAsync())
            user.DefaultTenantId = null;

        _context.Tenants.Remove(tenant);
        await _context.SaveChangesAsync();
    }

    private IQueryable<ITenantScoped> RowsOf(Type type, int tenantId) =>
        (IQueryable<ITenantScoped>)typeof(TenantRepository)
            .GetMethod(nameof(RowsOfType), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(type)
            .Invoke(this, [tenantId])!;

    // Without filters: it is about another tenant, and deleted records that are kept count too.
    private IQueryable<ITenantScoped> RowsOfType<T>(int tenantId) where T : class, ITenantScoped =>
        _context.Set<T>().IgnoreQueryFilters().Where(e => e.TenantId == tenantId);

    public async Task<IList<TenantSummaryResult>> GetActiveTenantSummariesAsync(string? search = null)
    {
        var query = _context.Tenants.Where(t => t.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.ToLower();
            query = query.Where(t => t.Name.ToLower().Contains(term));
        }

        query = query.OrderBy(t => t.Name);

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Take(20);

        return await query
            .Select(t => new TenantSummaryResult { Id = t.Id, Name = t.Name })
            .ToListAsync();
    }

    public async Task<bool> IsActiveTenantAsync(int tenantId)
    {
        return await _context.Tenants.AnyAsync(t => t.Id == tenantId && t.IsActive);
    }

    private static TenantResult MapToResult(Tenant tenant) => new()
    {
        Id = tenant.Id,
        Name = tenant.Name,
        TenantType = tenant.TenantType.ToString(),
        CountryId = tenant.CountryId,
        StateId = tenant.StateId,
        CityId = tenant.CityId,
        CountryName = tenant.Country?.Name,
        StateName = tenant.State?.Name,
        CityName = tenant.City?.Name,
        Phone = tenant.Phone,
        UrlSite = tenant.UrlSite,
        Email = tenant.Email,
        IsActive = tenant.IsActive,
        AttachmentRetentionDays = tenant.AttachmentRetentionDays
    };

    private static Tenant MapFromRequest(UpsertTenantRequest request)
    {
        var tenant = new Tenant();
        UpdateFromRequest(tenant, request);
        return tenant;
    }

    private static void UpdateFromRequest(Tenant tenant, UpsertTenantRequest request)
    {
        tenant.Name = request.Name;
        tenant.TenantType = request.TenantType != null ? Enum.Parse<TenantType>(request.TenantType) : TenantType.Standard;
        tenant.CountryId = request.CountryId;
        tenant.StateId = request.StateId;
        tenant.CityId = request.CityId;
        tenant.Phone = string.IsNullOrEmpty(request.Phone) ? null : request.Phone;
        tenant.UrlSite = string.IsNullOrEmpty(request.UrlSite) ? null : request.UrlSite;
        tenant.Email = string.IsNullOrEmpty(request.Email) ? null : request.Email;
        tenant.IsActive = request.IsActive;
        tenant.AttachmentRetentionDays = request.AttachmentRetentionDays;
    }
}
