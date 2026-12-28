using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Household;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Xunit;

namespace Hekutenantcoreapp.Tests.Household;

public class LedgerServicesTests
{
    private readonly string _database = Guid.NewGuid().ToString();
    private readonly Guid _common = Guid.NewGuid();
    private readonly Guid _trips = Guid.NewGuid();
    private readonly Guid _food = Guid.NewGuid();

    private static readonly IStringLocalizer<HouseholdMessages> Localizer = HouseholdTest.Localizer;

    // Every call uses its own context, like separate requests.
    private HekutenantcoreappDbContext CreateContext() => HouseholdTest.CreateContext(_database);

    private LedgerAccountService Accounts() => new(CreateContext(), Localizer);
    private LedgerCatalogService Catalogs() => new(CreateContext(), Localizer);
    private LedgerPeriodService Periods() => new(CreateContext(), Localizer);

    private LedgerTransactionService Transactions()
    {
        var context = CreateContext();
        return new(context, Localizer, new LedgerAccountService(context, Localizer), new LedgerCatalogService(context, Localizer));
    }

    private async Task SeedAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
        context.AddRange(
            new LedgerAccount { Id = _common, Name = "Común", CurrencyCode = "COP" },
            new LedgerAccount { Id = _trips, Name = "Viajes", CurrencyCode = "COP" },
            new LedgerCategory { Id = _food, Name = "Alimentación" });
        await context.SaveChangesAsync();
    }

    private SaveLedgerTransactionRequest Expense(long amount = 1000, int version = 0) => new()
    {
        Type = LedgerTransactionType.Expense, Date = new DateOnly(2026, 12, 5), PeriodCode = 202611, Version = version,
        AccountId = _common, CategoryId = _food, Amount = amount, Description = "Almuerzo"
    };

    private async Task<long> CashAsync(Guid accountId) => (await Accounts().GetAllAsync()).Single(a => a.Id == accountId).Cash;

    private static async Task AssertErrorAsync(string key, Func<Task> action) =>
        Assert.Equal(key, (await Assert.ThrowsAnyAsync<UserMessageException>(action)).Message);

    [Fact]
    public async Task Balances_Follow_Creating_Editing_And_Deleting()
    {
        await SeedAsync();

        var created = await Transactions().CreateAsync(Expense(1000));
        Assert.Equal((1, 1000L, "Alimentación"), (created.Version, created.Amount, created.CategoryName));
        Assert.Equal(-1000, await CashAsync(_common));

        // Only the amount changes: it lives in the entries, and the version must still go up.
        var updated = await Transactions().UpdateAsync(created.Id, Expense(2500, created.Version));
        Assert.Equal((2, 2500L), (updated.Version, updated.Amount));
        Assert.Equal(-2500, await CashAsync(_common));

        await Transactions().DeleteAsync(created.Id, updated.Version);
        Assert.Equal(0, await CashAsync(_common));
        Assert.Null(await Transactions().GetByIdAsync(created.Id));
    }

    [Fact]
    public async Task A_Deleted_Transaction_Keeps_Its_Row_With_A_New_Version()
    {
        await SeedAsync();
        var created = await Transactions().CreateAsync(Expense());

        await Transactions().DeleteAsync(created.Id, created.Version);

        await using var context = CreateContext();
        var row = await context.Set<LedgerTransaction>().IgnoreQueryFilters([QueryFilterNames.SoftDelete]).SingleAsync();
        Assert.True(row.IsDeleted);
        Assert.NotNull(row.DeletedAt);
        Assert.Equal(2, row.Version);
    }

    [Fact]
    public async Task Pending_Transactions_Are_Shown_Apart_From_The_Balance()
    {
        await SeedAsync();
        var request = Expense(700);
        request.Status = LedgerTransactionStatus.Pending;
        await Transactions().CreateAsync(request);

        var account = (await Accounts().GetAllAsync()).Single(a => a.Id == _common);

        Assert.Equal((0L, -700L), (account.Cash, account.PendingCash));
    }

    [Fact]
    public async Task An_Old_Copy_Cannot_Overwrite_Or_Delete_A_Newer_One()
    {
        await SeedAsync();
        var created = await Transactions().CreateAsync(Expense());
        await Transactions().UpdateAsync(created.Id, Expense(2000, created.Version));

        await Assert.ThrowsAsync<LedgerConflictException>(() => Transactions().UpdateAsync(created.Id, Expense(3000, created.Version)));
        await Assert.ThrowsAsync<LedgerConflictException>(() => Transactions().DeleteAsync(created.Id, created.Version));
        Assert.Equal(-2000, await CashAsync(_common));
    }

    [Fact]
    public async Task Sending_The_Same_New_Transaction_Twice_Saves_It_Once()
    {
        await SeedAsync();
        var request = Expense(1000);
        request.Id = Guid.NewGuid();

        var first = await Transactions().CreateAsync(request);
        var second = await Transactions().CreateAsync(request);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(-1000, await CashAsync(_common));

        await Transactions().DeleteAsync(first.Id, first.Version);
        await Assert.ThrowsAsync<LedgerConflictException>(() => Transactions().CreateAsync(request));
    }

    [Fact]
    public async Task A_Closed_Period_Accepts_No_Changes_Until_It_Is_Reopened()
    {
        await SeedAsync();
        var created = await Transactions().CreateAsync(Expense());
        await Periods().SetStatusAsync(202611, LedgerPeriodStatus.Closed);

        var moveOut = Expense(version: created.Version);
        moveOut.PeriodCode = 202612;
        await AssertErrorAsync("PeriodClosed", () => Transactions().CreateAsync(Expense()));
        await AssertErrorAsync("PeriodClosed", () => Transactions().UpdateAsync(created.Id, moveOut));
        await AssertErrorAsync("PeriodClosed", () => Transactions().DeleteAsync(created.Id, created.Version));
        Assert.True((await Transactions().GetByIdAsync(created.Id))!.PeriodClosed);

        await Periods().SetStatusAsync(202611, LedgerPeriodStatus.Open);
        await Transactions().UpdateAsync(created.Id, moveOut);
    }

    [Fact]
    public async Task A_Period_With_Pending_Transactions_Cannot_Be_Closed()
    {
        await SeedAsync();
        var request = Expense();
        request.Status = LedgerTransactionStatus.Pending;
        await Transactions().CreateAsync(request);

        await AssertErrorAsync("PeriodHasPending", () => Periods().SetStatusAsync(202611, LedgerPeriodStatus.Closed));
    }

    [Fact]
    public async Task Period_Totals_Ignore_Money_Moved_Between_Accounts()
    {
        await SeedAsync();
        await Transactions().CreateAsync(Expense(300));
        var income = Expense(1000);
        income.Type = LedgerTransactionType.Income;
        await Transactions().CreateAsync(income);
        var transfer = Expense(500);
        (transfer.Type, transfer.TargetAccountId, transfer.CategoryId) = (LedgerTransactionType.Transfer, _trips, null);
        await Transactions().CreateAsync(transfer);

        var period = Assert.Single(await Periods().GetAllAsync());

        Assert.Equal((202611, 3, LedgerPeriodStatus.Open), (period.Code, period.TransactionCount, period.Status));
        Assert.Equal(new LedgerPeriodTotalResult("COP", 1000, 300), Assert.Single(period.Totals));
        Assert.Equal(500, await CashAsync(_trips));
    }

    [Fact]
    public async Task What_Is_In_Use_Can_Be_Deactivated_But_Not_Deleted()
    {
        await SeedAsync();
        var created = await Transactions().CreateAsync(Expense());
        await AssertErrorAsync("InUse", () => Catalogs().DeleteAsync(LedgerCatalog.Categories, _food, 1));
        await AssertErrorAsync("InUse", () => Accounts().DeleteAsync(_common, 1));

        await Catalogs().UpdateAsync(LedgerCatalog.Categories, _food, new() { Name = "Alimentación", IsActive = false, Version = 1 });
        await Accounts().UpdateAsync(_common, new() { Name = "Común", CurrencyCode = "COP", IsActive = false, Version = 1 });

        await AssertErrorAsync("AccountInactive", () => Transactions().CreateAsync(Expense()));
        // The transaction that already used them can still be edited.
        await Transactions().UpdateAsync(created.Id, Expense(50, created.Version));

        await Accounts().UpdateAsync(_common, new() { Name = "Común", CurrencyCode = "COP", IsActive = true, Version = 2 });
        await AssertErrorAsync("CatalogItemNotAvailable", () => Transactions().CreateAsync(Expense()));
    }

    [Fact]
    public async Task An_Account_With_Transactions_Keeps_Its_Currency()
    {
        await SeedAsync();
        await Transactions().CreateAsync(Expense());

        await AssertErrorAsync("AccountTypeLocked", () => Accounts().UpdateAsync(_common, new() { Name = "Común", CurrencyCode = "USD", Version = 1 }));
        await AssertErrorAsync("AccountTypeLocked", () => Accounts().UpdateAsync(_common,
            new() { Name = "Común", CurrencyCode = "COP", Type = LedgerAccountType.Person, Version = 1 }));
        await Accounts().UpdateAsync(_trips, new() { Name = "Viajes", CurrencyCode = "USD", Version = 1 });
    }

    [Fact]
    public async Task Names_Are_Unique_Without_Counting_Capitals_Or_Deleted_Items()
    {
        await SeedAsync();
        await AssertErrorAsync("NameTaken", () => Catalogs().CreateAsync(LedgerCatalog.Categories, new() { Name = " alimentación " }));
        // Another list may use the same name.
        await Catalogs().CreateAsync(LedgerCatalog.Events, new() { Name = "Alimentación" });

        await Catalogs().DeleteAsync(LedgerCatalog.Categories, _food, 1);
        await Catalogs().CreateAsync(LedgerCatalog.Categories, new() { Name = "Alimentación" });
    }

    [Fact]
    public async Task A_Date_With_A_Mistyped_Year_Is_Refused()
    {
        await SeedAsync();
        var request = Expense();
        request.Date = new DateOnly(206, 1, 24);

        await AssertErrorAsync("DateInvalid", () => Transactions().CreateAsync(request));
    }

    [Fact]
    public async Task The_List_Filters_By_Either_Account_And_Finds_Words_In_Any_Order()
    {
        await SeedAsync();
        var transfer = Expense(500);
        (transfer.Type, transfer.TargetAccountId, transfer.CategoryId, transfer.Description) =
            (LedgerTransactionType.Transfer, _trips, null, "Ahorro para Cartagena");
        await Transactions().CreateAsync(transfer);
        await Transactions().CreateAsync(Expense());

        Assert.Equal(1, (await Transactions().GetPageAsync(new() { AccountId = _trips })).TotalCount);
        Assert.Equal(2, (await Transactions().GetPageAsync(new() { AccountId = _common })).TotalCount);
        var found = Assert.Single((await Transactions().GetPageAsync(new() { Search = "cartagena ahorro" })).Items);
        Assert.Equal(["Común", "Viajes"], found.Entries.Select(e => e.AccountName));
    }
}
