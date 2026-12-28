using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hekutenantcoreapp.Infrastructure.Household;

public class LedgerAccountService(HekutenantcoreappDbContext context, IStringLocalizer<HouseholdMessages> localizer)
    : HouseholdServiceBase(context, localizer), ILedgerAccountService
{
    public async Task<IReadOnlyList<LedgerAccountResult>> GetAllAsync()
    {
        var accounts = await Context.Set<LedgerAccount>().AsNoTracking().OrderBy(a => a.Name).ToListAsync();
        var sums = await Context.Set<LedgerEntry>()
            .GroupBy(e => new { e.AccountId, e.Transaction!.Status })
            .Select(g => new { g.Key.AccountId, g.Key.Status, Cash = g.Sum(e => e.Cash), Credit = g.Sum(e => e.Credit) })
            .ToListAsync();

        return accounts.Select(a =>
        {
            var confirmed = sums.FirstOrDefault(s => s.AccountId == a.Id && s.Status == LedgerTransactionStatus.Confirmed);
            var pending = sums.FirstOrDefault(s => s.AccountId == a.Id && s.Status == LedgerTransactionStatus.Pending);
            return new LedgerAccountResult(a.Id, a.Version, a.Name, a.Type, a.CurrencyCode, a.PersonId, a.IsActive,
                confirmed?.Cash ?? 0, confirmed?.Credit ?? 0, pending?.Cash ?? 0, pending?.Credit ?? 0);
        }).ToList();
    }

    public async Task<LedgerAccountResult> CreateAsync(SaveLedgerAccountRequest request)
    {
        if (await WasAlreadyCreatedAsync<LedgerAccount>(request.Id)) return await GetResultAsync(request.Id!.Value);

        var account = new LedgerAccount { Id = NewId(request.Id) };
        await ApplyAsync(account, request);
        Context.Add(account);
        await SaveAsync();
        return await GetResultAsync(account.Id);
    }

    public async Task<LedgerAccountResult> UpdateAsync(Guid id, SaveLedgerAccountRequest request)
    {
        var account = await GetForChangeAsync<LedgerAccount>(id, request.Version);

        // Existing amounts would change meaning: another currency, or cash on a person's account.
        var changesMeaning = account.CurrencyCode != request.CurrencyCode ||
            (account.Type == LedgerAccountType.Person) != (request.Type == LedgerAccountType.Person);
        if (changesMeaning && await IsUsedAsync(id)) throw Error("AccountTypeLocked");

        await ApplyAsync(account, request);
        await SaveAsync();
        return await GetResultAsync(id);
    }

    public async Task DeleteAsync(Guid id, int version)
    {
        var account = await GetForChangeAsync<LedgerAccount>(id, version);
        if (await IsUsedAsync(id)) throw Error("InUse");

        MarkDeleted(account);
        await SaveAsync();
    }

    private Task<bool> IsUsedAsync(Guid id) => Context.Set<LedgerEntry>().AnyAsync(e => e.AccountId == id);

    private async Task<LedgerAccountResult> GetResultAsync(Guid id) => (await GetAllAsync()).Single(a => a.Id == id);

    private async Task ApplyAsync(LedgerAccount account, SaveLedgerAccountRequest request)
    {
        var name = RequireText(request.Name, "NameRequired");
        if (await Context.Set<LedgerAccount>().AnyAsync(a => a.Id != account.Id && a.Name.ToLower() == name.ToLower()))
            throw Error("NameTaken", name);
        if (!await Context.Set<Currency>().AnyAsync(c => c.Code == request.CurrencyCode)) throw Error("CurrencyNotFound");

        var personId = request.Type == LedgerAccountType.Person ? request.PersonId : null;
        if (personId != null && !await Context.Set<Person>().AnyAsync(p => p.Id == personId)) throw Error("PersonNotFound");

        account.Name = name;
        account.Type = request.Type;
        account.CurrencyCode = request.CurrencyCode;
        account.PersonId = personId;
        account.IsActive = request.IsActive;
    }
}
