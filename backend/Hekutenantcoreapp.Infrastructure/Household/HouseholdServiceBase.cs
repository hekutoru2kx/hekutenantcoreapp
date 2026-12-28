using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hekutenantcoreapp.Infrastructure.Household;

public abstract class HouseholdServiceBase(HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer)
{
    protected HekutenantcoreappDbContext Context { get; } = context;

    protected UserMessageException Error(string key, params object[] args) => new(localizer[key, args]);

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

    protected async Task SaveAsync()
    {
        try
        {
            await Context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone saved between our read and our write.
            throw Conflict();
        }
    }

    protected string RequireText(string? text, string errorKey) =>
        string.IsNullOrWhiteSpace(text) ? throw Error(errorKey) : text.Trim();
}
