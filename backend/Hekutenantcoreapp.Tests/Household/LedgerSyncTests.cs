using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Household;
using Hekutenantcoreapp.Infrastructure.Logging;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Hekutenantcoreapp.Tests.Household;

public class LedgerSyncTests
{
    private readonly string _database = Guid.NewGuid().ToString();
    private readonly Guid _common = Guid.NewGuid();
    private readonly Guid _food = Guid.NewGuid();

    // Every call uses its own context, like separate requests.
    private HekutenantcoreappDbContext CreateContext() => HouseholdTest.CreateContext(_database);
    private LedgerPeriodService Periods() => new(CreateContext(), HouseholdTest.Localizer);

    private LedgerSyncService Sync()
    {
        var context = CreateContext();
        var accounts = new LedgerAccountService(context, HouseholdTest.Localizer);
        var catalogs = new LedgerCatalogService(context, HouseholdTest.Localizer);
        return new(context, HouseholdTest.Localizer, NullCategoryLogger.Instance, accounts, catalogs,
            new LedgerTransactionService(context, HouseholdTest.Localizer, accounts, catalogs));
    }

    private Task<LedgerSyncChangesResult> PullAsync(long after = 0, int limit = 500) => Sync().GetChangesAsync(after, limit, "user");

    private Task<IReadOnlyList<LedgerSyncChangeResult>> PushAsync(params LedgerSyncChange[] changes) => Sync().ApplyAsync(changes, _ => true);

    private static LedgerSyncChange Account(Guid id, string name, int version = 0) => new()
    {
        ChangeId = Guid.NewGuid(), Kind = LedgerSyncKind.Account, Id = id, Version = version, Account = new() { Name = name, CurrencyCode = "COP" }
    };

    private static LedgerSyncChange Category(Guid id, string name, int version = 0) => new()
    {
        ChangeId = Guid.NewGuid(), Kind = LedgerSyncKind.Category, Id = id, Version = version, Item = new() { Name = name }
    };

    private LedgerSyncChange Expense(Guid id, long amount, int version = 0, int period = 202612, string description = "Almuerzo") => new()
    {
        ChangeId = Guid.NewGuid(), Kind = LedgerSyncKind.Transaction, Id = id, Version = version,
        Transaction = new()
        {
            Type = LedgerTransactionType.Expense, Date = new DateOnly(2026, 12, 5), PeriodCode = period,
            AccountId = _common, CategoryId = _food, Amount = amount, Description = description
        }
    };

    private static LedgerSyncChange Delete(Guid id, int version) => new()
    {
        ChangeId = Guid.NewGuid(), Kind = LedgerSyncKind.Transaction, Id = id, Version = version, Delete = true
    };

    private async Task SeedAsync() => Assert.All(
        await PushAsync(Account(_common, "Común"), Category(_food, "Alimentación")), r => Assert.Equal(LedgerSyncStatus.Applied, r.Status));

    private static (LedgerSyncStatus, string?)[] Outcome(IEnumerable<LedgerSyncChangeResult> results) => results.Select(r => (r.Status, r.Code)).ToArray();

    private static readonly (LedgerSyncStatus, string?) Applied = (LedgerSyncStatus.Applied, null);

    [Fact]
    public async Task A_Phone_Receives_Only_What_Changed_Since_Last_Time()
    {
        await SeedAsync();
        var id = Guid.NewGuid();
        await PushAsync(Expense(id, 1000));

        var first = await PullAsync();
        Assert.Equal((false, false), (first.HasMore, first.Reset));
        Assert.Equal("Común", Assert.Single(first.Accounts).Name);
        Assert.Equal((1000L, 1, false), (first.Transactions[0].Amount, first.Transactions[0].Version, first.Transactions[0].IsDeleted));
        Assert.Equal(new LedgerSyncEntry(_common, -1000, 0), Assert.Single(first.Transactions[0].Entries));

        var nothing = await PullAsync(first.LastChange);
        Assert.Equal((first.LastChange, 0, 0), (nothing.LastChange, nothing.Transactions.Count, nothing.Accounts.Count));

        await PushAsync(Delete(id, 1));
        await Periods().SetStatusAsync(202611, LedgerPeriodStatus.Closed);
        var second = await PullAsync(first.LastChange);
        Assert.True(Assert.Single(second.Transactions).IsDeleted);
        Assert.Equal(new LedgerSyncPeriod(202611, LedgerPeriodStatus.Closed), Assert.Single(second.Periods));
        Assert.Empty(second.Accounts);
    }

    [Fact]
    public async Task Pages_Bring_Everything_Once()
    {
        await SeedAsync();
        await PushAsync(Enumerable.Range(1, 9).Select(i => Expense(Guid.NewGuid(), i)).ToArray());

        var (after, seen, pages) = (0L, new List<Guid>(), 0);
        LedgerSyncChangesResult page;
        do
        {
            page = await PullAsync(after, limit: 4);
            seen.AddRange(page.Accounts.Select(a => a.Id).Concat(page.Categories.Select(c => c.Id)).Concat(page.Transactions.Select(t => t.Id)));
            (after, pages) = (page.LastChange, pages + 1);
        } while (page.HasMore);

        Assert.Equal((3, 11, 11), (pages, seen.Count, seen.Distinct().Count()));
    }

    [Fact]
    public async Task A_Phone_That_Knows_A_Newer_Number_Starts_Again()
    {
        await SeedAsync();
        var result = await PullAsync(after: 9999);
        Assert.True(result.Reset);
        Assert.Single(result.Accounts);
    }

    [Fact]
    public async Task Records_Without_A_Number_Are_Found_By_A_New_Phone()
    {
        await SeedAsync();
        await using (var context = CreateContext())
        {
            // Saved by a version of the app that knew nothing about numbers.
            context.Add(new LedgerEvent { Id = Guid.NewGuid(), Name = "Navidad" });
            await context.SaveChangesAsync();
        }

        var result = await PullAsync();
        Assert.Equal("Navidad", Assert.Single(result.Events).Name);
        Assert.Empty((await PullAsync(result.LastChange)).Events);
    }

    [Fact]
    public async Task Sending_The_Same_Changes_Again_Changes_Nothing()
    {
        await SeedAsync();
        var id = Guid.NewGuid();
        // Made offline one after the other: each is based on the version the one before will leave.
        LedgerSyncChange[] changes = [Expense(id, 1000), Expense(id, 2000, version: 1), Expense(id, 3000, version: 2)];

        var first = await PushAsync(changes);
        Assert.Equal([1, 2, 3], first.Select(r => r.Version));
        var last = (await PullAsync()).LastChange;

        // The answer got lost: all of it again, and then only the end of it.
        Assert.Equal(first, await PushAsync(changes));
        Assert.Equal(first.Skip(1), await PushAsync(changes[1..]));
        var after = await PullAsync();
        Assert.Equal((last, 3000L), (after.LastChange, Assert.Single(after.Transactions).Amount));
    }

    [Fact]
    public async Task Changes_Based_On_An_Old_Copy_Are_Conflicts()
    {
        await SeedAsync();
        var id = Guid.NewGuid();
        await PushAsync(Expense(id, 1000));
        await PushAsync(Expense(id, 2000, version: 1));

        // Another phone, still on version 1, made two edits. The second is based on "version 2", which
        // exists but is someone else's: it must not go through.
        var results = await PushAsync(Expense(id, 5000, version: 1), Expense(id, 6000, version: 2), Expense(Guid.NewGuid(), 7));

        Assert.Equal([(LedgerSyncStatus.Conflict, "Conflict"), (LedgerSyncStatus.Rejected, "SyncEarlierChangeFailed"), Applied], Outcome(results));
        Assert.Equal(2000, (await PullAsync()).Transactions.Single(t => t.Id == id).Amount);
    }

    [Fact]
    public async Task Editing_What_Someone_Deleted_Is_A_Conflict_But_Deleting_It_Again_Is_Fine()
    {
        await SeedAsync();
        var id = Guid.NewGuid();
        await PushAsync(Expense(id, 1000));
        await PushAsync(Delete(id, 1));

        Assert.Equal([(LedgerSyncStatus.Conflict, "NotFound")], Outcome(await PushAsync(Expense(id, 5, version: 1))));
        Assert.Equal([Applied], Outcome(await PushAsync(Delete(id, 1))));
        // Created again with the same id by a phone that never heard of the deletion.
        Assert.Equal([(LedgerSyncStatus.Conflict, "Conflict")], Outcome(await PushAsync(Expense(id, 1000))));
    }

    [Fact]
    public async Task A_Change_For_A_Closed_Period_Is_Refused_And_The_Rest_Is_Saved()
    {
        await SeedAsync();
        await Periods().SetStatusAsync(202611, LedgerPeriodStatus.Closed);
        var late = Guid.NewGuid();

        var results = await PushAsync(Expense(late, 10, period: 202611), Expense(Guid.NewGuid(), 20));
        Assert.Equal([(LedgerSyncStatus.Rejected, "PeriodClosed"), Applied], Outcome(results));

        // Moved to an open period by the person, as a new change of the same record.
        Assert.Equal([Applied], Outcome(await PushAsync(Expense(late, 10, period: 202612))));
    }

    [Fact]
    public async Task One_Bad_Change_Does_Not_Block_The_Others()
    {
        await SeedAsync();
        var results = await PushAsync(
            Expense(Guid.NewGuid(), 1, description: new string('x', 301)),
            Category(Guid.NewGuid(), "alimentación"),
            new() { ChangeId = Guid.NewGuid(), Id = Guid.NewGuid(), Kind = LedgerSyncKind.Account },
            Expense(Guid.NewGuid(), 20));

        Assert.Equal([(LedgerSyncStatus.Rejected, "SyncChangeInvalid"), (LedgerSyncStatus.Rejected, "NameTaken"),
            (LedgerSyncStatus.Rejected, "SyncChangeInvalid"), Applied], Outcome(results));
    }

    [Fact]
    public async Task Each_Change_Needs_Its_Own_Permission()
    {
        await SeedAsync();
        var id = Guid.NewGuid();
        await PushAsync(Expense(id, 1000));

        var results = await Sync().ApplyAsync(
            [Expense(Guid.NewGuid(), 1), Expense(id, 2, version: 1), Delete(Guid.NewGuid(), 1), Category(Guid.NewGuid(), "Hogar")],
            permission => permission == LedgerPermission.Create);

        Assert.Equal([Applied, .. Enumerable.Repeat((LedgerSyncStatus.Rejected, (string?)"SyncNotAllowed"), 3)], Outcome(results));
    }
}
