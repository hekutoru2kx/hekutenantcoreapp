using Hekutenantcoreapp.Domain.Common;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Household;
using Hekutenantcoreapp.Infrastructure.Household.Import;
using Hekutenantcoreapp.Infrastructure.Logging;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static Hekutenantcoreapp.Tests.Household.HouseholdTest;

namespace Hekutenantcoreapp.Tests.Household;

// Two households in one database. Whatever one of them does, it must not see or change the other's.
public class LedgerTenantIsolationTests
{
    private const int Ours = 1;
    private const int Theirs = 2;

    private readonly string _database = Guid.NewGuid().ToString();

    private HekutenantcoreappDbContext Context(int? tenantId) => CreateContext(_database, tenantId);
    private LedgerAccountService Accounts(int? tenantId) => new(Context(tenantId), Localizer);
    private LedgerCatalogService Catalogs(int? tenantId) => new(Context(tenantId), Localizer);
    private LedgerPeriodService Periods(int? tenantId) => new(Context(tenantId), Localizer);
    private LedgerImportService Import(int tenantId) => new(Context(tenantId), Localizer, NullCategoryLogger.Instance);

    private LedgerTransactionService Transactions(int? tenantId)
    {
        var context = Context(tenantId);
        return new(context, Localizer, new LedgerAccountService(context, Localizer), new LedgerCatalogService(context, Localizer));
    }

    private LedgerReportService Reports(int? tenantId)
    {
        var context = Context(tenantId);
        return new(context, Localizer, new LedgerAccountService(context, Localizer));
    }

    private LedgerSyncService Sync(int? tenantId)
    {
        var context = Context(tenantId);
        var (accounts, catalogs) = (new LedgerAccountService(context, Localizer), new LedgerCatalogService(context, Localizer));
        return new(context, Localizer, NullCategoryLogger.Instance, accounts, catalogs, new LedgerTransactionService(context, Localizer, accounts, catalogs));
    }

    private async Task<LedgerSyncChangeResult> SendAsync(int tenantId, LedgerSyncChange change) =>
        Assert.Single(await Sync(tenantId).ApplyAsync([change], _ => true));

    private sealed record Seeded(Guid Account, Guid Category, LedgerTransactionResult Transaction);

    // The same names in both households, on purpose.
    private async Task<Seeded> SeedAsync(int tenantId, long amount)
    {
        var account = (await Accounts(tenantId).CreateAsync(new() { Name = "Común", CurrencyCode = "COP" })).Id;
        var category = (await Catalogs(tenantId).CreateAsync(LedgerCatalog.Categories, new() { Name = "Alimentación" })).Id;
        return new(account, category, await Transactions(tenantId).CreateAsync(Expense(account, category, amount)));
    }

    private static SaveLedgerTransactionRequest Expense(Guid account, Guid? category, long amount, int version = 0) => new()
    {
        Type = LedgerTransactionType.Expense, Date = new DateOnly(2026, 12, 5), PeriodCode = 202612, Version = version,
        AccountId = account, CategoryId = category, Amount = amount, Description = "Almuerzo"
    };

    private static async Task AssertErrorAsync(string key, Func<Task> action) =>
        Assert.Equal(key, (await Assert.ThrowsAnyAsync<UserMessageException>(action)).Message);

    [Fact]
    public async Task Each_Household_Sees_Only_Its_Own_Numbers()
    {
        await SeedAsync(Ours, 1000);
        var theirs = await SeedAsync(Theirs, 70);

        Assert.Equal(-1000, Assert.Single(await Accounts(Ours).GetAllAsync()).Cash);
        Assert.Equal(-70, Assert.Single(await Accounts(Theirs).GetAllAsync()).Cash);
        Assert.Single(await Catalogs(Ours).GetAllAsync(LedgerCatalog.Categories));
        Assert.Equal(1000, Assert.Single((await Transactions(Ours).GetPageAsync(new())).Items).Amount);
        Assert.Equal(1000, Assert.Single(Assert.Single(await Periods(Ours).GetAllAsync()).Totals).Expense);
        Assert.Equal(1000, Assert.Single((await Reports(Ours).GetSummaryAsync(new())).Currencies).Total.Expense);

        Assert.Null(await Transactions(Ours).GetByIdAsync(theirs.Transaction.Id));
        Assert.Equal(0, (await Transactions(Ours).GetPageAsync(new() { AccountId = theirs.Account })).TotalCount);
        Assert.Empty((await Reports(Ours).GetSummaryAsync(new() { AccountId = theirs.Account })).Currencies);
    }

    [Fact]
    public async Task Another_Households_Records_Cannot_Be_Changed_Or_Used()
    {
        var ours = await SeedAsync(Ours, 1000);
        var theirs = await SeedAsync(Theirs, 70);
        var id = theirs.Transaction.Id;

        await AssertErrorAsync("NotFound", () => Transactions(Ours).UpdateAsync(id, Expense(ours.Account, ours.Category, 5, 1)));
        await AssertErrorAsync("NotFound", () => Transactions(Ours).DeleteAsync(id, 1));
        await AssertErrorAsync("NotFound", () => Accounts(Ours).UpdateAsync(theirs.Account, new() { Name = "X", CurrencyCode = "COP", Version = 1 }));
        await AssertErrorAsync("NotFound", () => Accounts(Ours).DeleteAsync(theirs.Account, 1));
        await AssertErrorAsync("NotFound", () => Catalogs(Ours).DeleteAsync(LedgerCatalog.Categories, theirs.Category, 1));

        await AssertErrorAsync("AccountNotFound", () => Transactions(Ours).CreateAsync(Expense(theirs.Account, ours.Category, 5)));
        await AssertErrorAsync("CatalogItemNotAvailable", () => Transactions(Ours).CreateAsync(Expense(ours.Account, theirs.Category, 5)));
        var transfer = Expense(ours.Account, null, 5);
        (transfer.Type, transfer.TargetAccountId) = (LedgerTransactionType.Transfer, theirs.Account);
        await AssertErrorAsync("AccountNotFound", () => Transactions(Ours).CreateAsync(transfer));

        Assert.Equal(70, (await Transactions(Theirs).GetByIdAsync(id))!.Amount);
    }

    [Fact]
    public async Task Sending_The_Id_Of_Another_Households_Record_Reveals_Nothing()
    {
        var ours = await SeedAsync(Ours, 1000);
        var theirs = await SeedAsync(Theirs, 70);
        var request = Expense(ours.Account, ours.Category, 5);
        request.Id = theirs.Transaction.Id;

        // Not "already created", which would answer with their transaction: the database refuses the repeated id.
        await Assert.ThrowsAnyAsync<ArgumentException>(() => Transactions(Ours).CreateAsync(request));

        await Transactions(Theirs).DeleteAsync(theirs.Transaction.Id, 1);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => Transactions(Ours).CreateAsync(request));
    }

    [Fact]
    public async Task People_Of_Another_Household_Cannot_Be_Chosen()
    {
        var ours = await SeedAsync(Ours, 1000);
        await using (var context = Context(null))
        {
            context.Persons.AddRange(
                new Person { Id = 1, TenantId = Ours, UserId = "user", FirstName = "Ana" },
                new Person { Id = 2, TenantId = Theirs, UserId = "user", FirstName = "Ana, en la otra casa" });
            await context.SaveChangesAsync();
        }

        var options = await Transactions(Ours).GetOptionsAsync("user");
        Assert.Equal(1, Assert.Single(options.Actors).PersonId);
        Assert.Equal(1, options.CurrentPersonId);
        Assert.Equal(2, (await Transactions(Theirs).GetOptionsAsync("user")).CurrentPersonId);

        var request = Expense(ours.Account, ours.Category, 5);
        request.ActorPersonId = 2;
        await AssertErrorAsync("PersonNotFound", () => Transactions(Ours).CreateAsync(request));
        await AssertErrorAsync("PersonNotFound", () => Accounts(Ours).CreateAsync(
            new() { Name = "Ana", CurrencyCode = "COP", Type = LedgerAccountType.Person, PersonId = 2 }));
        await AssertErrorAsync("PersonNotFound", () => Import(Ours).ImportAsync(
            LedgerImportTests.Sheet(LedgerImportTests.Lunch), [new() { Name = "Héctor", PersonId = 2 }]));
    }

    [Fact]
    public async Task Closing_A_Period_Closes_It_For_One_Household()
    {
        var ours = await SeedAsync(Ours, 1000);
        var theirs = await SeedAsync(Theirs, 70);

        await Periods(Ours).SetStatusAsync(202612, LedgerPeriodStatus.Closed);

        await AssertErrorAsync("PeriodClosed", () => Transactions(Ours).CreateAsync(Expense(ours.Account, ours.Category, 5)));
        await Transactions(Theirs).CreateAsync(Expense(theirs.Account, theirs.Category, 5));
        await Periods(Theirs).SetStatusAsync(202612, LedgerPeriodStatus.Closed);
        await Periods(Ours).SetStatusAsync(202612, LedgerPeriodStatus.Open);

        Assert.Equal(LedgerPeriodStatus.Open, Assert.Single(await Periods(Ours).GetAllAsync()).Status);
        Assert.Equal(LedgerPeriodStatus.Closed, Assert.Single(await Periods(Theirs).GetAllAsync()).Status);
    }

    [Fact]
    public async Task Two_Households_Can_Import_The_Same_Spreadsheet()
    {
        foreach (var tenantId in new[] { Ours, Theirs })
        {
            var result = await Import(tenantId).ImportAsync(LedgerImportTests.Sheet(LedgerImportTests.Lunch), []);
            Assert.Equal((0, 1), (result.AlreadyImportedRows, result.NewRows));
            Assert.Equal([202601], result.PeriodsToClose);
        }

        Assert.Equal(1, (await Import(Ours).PreviewAsync(LedgerImportTests.Sheet(LedgerImportTests.Lunch))).AlreadyImportedRows);
        Assert.Equal(-2250000, Assert.Single(await Accounts(Ours).GetAllAsync()).Cash);
    }

    [Fact]
    public async Task A_Phone_Downloads_Only_Its_Household()
    {
        var ours = await SeedAsync(Ours, 1000);
        var theirs = await SeedAsync(Theirs, 70);
        await Transactions(Theirs).DeleteAsync(theirs.Transaction.Id, 1);

        var result = await Sync(Ours).GetChangesAsync(0, 500, "user");
        Assert.Equal(ours.Transaction.Id, Assert.Single(result.Transactions).Id);
        Assert.Equal(ours.Account, Assert.Single(result.Accounts).Id);
        Assert.Equal(ours.Category, Assert.Single(result.Categories).Id);
        // Each household counts its own changes, so the numbers don't tell how much the other one does.
        Assert.Equal((3, 4), (result.LastChange, (await Sync(Theirs).GetChangesAsync(0, 500, "user")).LastChange));
        Assert.Empty((await Sync(null).GetChangesAsync(0, 500, "user")).Transactions);
    }

    [Fact]
    public async Task A_Phone_Cannot_Change_Another_Households_Records()
    {
        var ours = await SeedAsync(Ours, 1000);
        var theirs = await SeedAsync(Theirs, 70);
        LedgerSyncChange Change(Guid id, Guid account, Guid category, int version) => new()
        {
            ChangeId = Guid.NewGuid(), Kind = LedgerSyncKind.Transaction, Id = id, Version = version, Transaction = Expense(account, category, 5)
        };

        Assert.Equal((LedgerSyncStatus.Conflict, "NotFound"), Outcome(await SendAsync(Ours, Change(theirs.Transaction.Id, ours.Account, ours.Category, 1))));
        Assert.Equal((LedgerSyncStatus.Rejected, "AccountNotFound"), Outcome(await SendAsync(Ours, Change(Guid.NewGuid(), theirs.Account, ours.Category, 0))));

        // Deleting what isn't there counts as done, but theirs stays.
        await SendAsync(Ours, new() { ChangeId = Guid.NewGuid(), Kind = LedgerSyncKind.Transaction, Id = theirs.Transaction.Id, Version = 1, Delete = true });
        Assert.Equal(70, (await Transactions(Theirs).GetByIdAsync(theirs.Transaction.Id))!.Amount);

        static (LedgerSyncStatus, string?) Outcome(LedgerSyncChangeResult result) => (result.Status, result.Code);
    }

    [Fact]
    public async Task A_Change_Received_From_Another_Household_Is_Not_Taken_As_Ours()
    {
        LedgerSyncChange Category() => new()
        {
            ChangeId = new Guid("11111111-1111-1111-1111-111111111111"), Kind = LedgerSyncKind.Category, Id = Guid.NewGuid(), Item = new() { Name = "Hogar" }
        };
        await SendAsync(Theirs, Category());
        await SendAsync(Ours, Category());

        Assert.Single(await Catalogs(Ours).GetAllAsync(LedgerCatalog.Categories));
    }

    [Fact]
    public async Task Without_A_Household_Nothing_Is_Shown_Or_Saved()
    {
        await SeedAsync(Ours, 1000);

        Assert.Empty(await Accounts(null).GetAllAsync());
        Assert.Empty(await Periods(null).GetAllAsync());
        Assert.Equal(0, (await Transactions(null).GetPageAsync(new())).TotalCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Accounts(null).CreateAsync(new() { Name = "X", CurrencyCode = "COP" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Periods(null).SetStatusAsync(202612, LedgerPeriodStatus.Closed));
    }

    // Fails when a table is added to the module without deciding who can see it.
    [Fact]
    public async Task Every_Table_Of_The_Module_Belongs_To_A_Household()
    {
        await using var context = Context(Ours);
        var entities = context.Model.GetEntityTypes().Where(e => e.ClrType.Namespace == typeof(LedgerAccount).Namespace).ToList();

        Assert.Equal(["Currency"], entities.Where(e => !typeof(ITenantScoped).IsAssignableFrom(e.ClrType)).Select(e => e.ClrType.Name));
        Type[] hasNoDeletedMark = [typeof(LedgerPeriod), typeof(LedgerChangeCounter), typeof(LedgerSyncedChange)];
        foreach (var entity in entities.Where(e => e.ClrType != typeof(Currency)))
        {
            Assert.NotNull(entity.FindDeclaredQueryFilter(QueryFilterNames.Tenant));
            Assert.Equal(!hasNoDeletedMark.Contains(entity.ClrType), entity.FindDeclaredQueryFilter(QueryFilterNames.SoftDelete) != null);
        }
    }
}
