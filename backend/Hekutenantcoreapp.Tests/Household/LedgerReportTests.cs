using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Household;
using Hekutenantcoreapp.Infrastructure.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Localization;
using Moq;
using System.Data.Common;
using Xunit;

namespace Hekutenantcoreapp.Tests.Household;

public class LedgerReportTests
{
    private static readonly Guid Common = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Trips = new("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Friend = new("00000000-0000-0000-0000-000000000003");
    private readonly Guid _food = Guid.NewGuid();
    private readonly Guid _beach = Guid.NewGuid();

    private readonly HekutenantcoreappDbContext _context = HouseholdTest.CreateContext(Guid.NewGuid().ToString());

    private LedgerReportService Service()
    {
        var localizer = new Mock<IStringLocalizer<HouseholdMessages>>().Object;
        return new(_context, localizer, new LedgerAccountService(_context, localizer));
    }

    private void Add(LedgerTransactionType type, int period, long amount, Guid? category = null, Guid? happening = null,
        Guid? target = null, LedgerTransactionStatus status = LedgerTransactionStatus.Confirmed, long credit = 0)
    {
        LedgerAccount Account(Guid id) => _context.Set<LedgerAccount>().Local.Single(a => a.Id == id);
        _context.Add(new LedgerTransaction
        {
            Id = Guid.NewGuid(), Type = type, Status = status, PeriodCode = period, Date = new DateOnly(2026, 1, 1), Description = "x",
            CategoryId = category, EventId = happening,
            Entries = LedgerRules.CreateEntries(type, Account(Common), target is { } id ? Account(id) : null, amount, credit)
        });
    }

    private async Task SeedAsync()
    {
        _context.AddRange(
            new LedgerAccount { Id = Common, Name = "Común", CurrencyCode = "COP" },
            new LedgerAccount { Id = Trips, Name = "Viajes", CurrencyCode = "COP" },
            new LedgerAccount { Id = Friend, Name = "Maribel", CurrencyCode = "COP", Type = LedgerAccountType.Person },
            new LedgerCategory { Id = _food, Name = "Alimentación" },
            new LedgerEvent { Id = _beach, Name = "Cancún 2023" });
        Add(LedgerTransactionType.Income, 202601, 1000);
        Add(LedgerTransactionType.Expense, 202601, 300, _food);
        Add(LedgerTransactionType.Expense, 202602, 200, _food, _beach);
        Add(LedgerTransactionType.Expense, 202602, 50);
        Add(LedgerTransactionType.Transfer, 202602, 400, target: Trips);
        Add(LedgerTransactionType.Loan, 202602, 70, target: Friend);
        Add(LedgerTransactionType.Adjustment, 202602, -30);
        Add(LedgerTransactionType.Expense, 202602, 9999, _food, status: LedgerTransactionStatus.Pending);
        await _context.SaveChangesAsync();
    }

    private async Task<LedgerReportCurrencyResult> SummaryAsync(LedgerReportQuery query) =>
        Assert.Single((await Service().GetSummaryAsync(query)).Currencies);

    [Fact]
    public async Task The_Total_Is_The_Real_Change_In_Money()
    {
        await SeedAsync();

        var report = await SummaryAsync(new());

        // Moving money between two accounts cancels out; lending to a person and adjusting do not.
        Assert.Equal(new LedgerReportAmounts(1000, 550, -100), report.Total);
        Assert.Equal((await _context.Set<LedgerEntry>().Where(e => e.Transaction!.Status == LedgerTransactionStatus.Confirmed).SumAsync(e => e.Cash)),
            report.Total.Income - report.Total.Expense + report.Total.Other);
    }

    [Fact]
    public async Task Groups_By_Category_With_The_Rest_At_The_End()
    {
        await SeedAsync();

        var report = await SummaryAsync(new());

        Assert.Equal(
            [new(_food.ToString(), "Alimentación", new(0, 500, 0)), new LedgerReportGroupResult(null, null, new(1000, 50, -100))], report.Groups);
        Assert.Equal([new(202601, new(1000, 300, 0)), new LedgerReportPeriodResult(202602, new(0, 250, -100))], report.Periods);
    }

    [Theory]
    [InlineData(LedgerReportGroup.Event, "Cancún 2023", 200)]
    [InlineData(LedgerReportGroup.Account, "Común", 550)]
    public async Task Groups_By_Other_Things(LedgerReportGroup group, string name, long expense)
    {
        await SeedAsync();
        Assert.Equal(expense, (await SummaryAsync(new() { GroupBy = group })).Groups.Single(g => g.Name == name).Amounts.Expense);
    }

    [Fact]
    public async Task Groups_By_Period_And_Filters()
    {
        await SeedAsync();

        var report = await SummaryAsync(new() { GroupBy = LedgerReportGroup.Period, CategoryId = _food });
        Assert.Equal(["202601", "202602"], report.Groups.Select(g => g.Id));

        Assert.Equal(200, (await SummaryAsync(new() { EventId = _beach })).Total.Expense);
        Assert.Equal(300, (await SummaryAsync(new() { ToPeriod = 202601 })).Total.Expense);
        Assert.Equal(new(0, 0, 400), (await SummaryAsync(new() { AccountId = Trips })).Total);

        // The range to choose from doesn't shrink with the filters.
        var empty = await Service().GetSummaryAsync(new() { FromPeriod = 203001 });
        Assert.Equal((202601, 202602, 0), (empty.FirstPeriod, empty.LastPeriod, empty.Currencies.Count));
    }

    private sealed class ReachedDatabase : Exception;

    private sealed class StopAtConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            throw new ReachedDatabase();
    }

    // The in-memory database runs any query; PostgreSQL only those that can be written as SQL. EF
    // writes the SQL before connecting, so getting as far as the connection proves it can.
    [Theory]
    [InlineData(LedgerReportGroup.Category)]
    [InlineData(LedgerReportGroup.Event)]
    [InlineData(LedgerReportGroup.Location)]
    [InlineData(LedgerReportGroup.Actor)]
    [InlineData(LedgerReportGroup.Account)]
    [InlineData(LedgerReportGroup.Period)]
    public async Task PostgreSql_Understands_Every_Group(LedgerReportGroup group)
    {
        await using var context = new HekutenantcoreappDbContext(
            new DbContextOptionsBuilder<HekutenantcoreappDbContext>().UseNpgsql("Host=none").AddInterceptors(new StopAtConnection()).Options,
            HouseholdTest.RequestFrom(1), NullCategoryLogger.Instance);
        var service = new LedgerReportService(context, new Mock<IStringLocalizer<HouseholdMessages>>().Object, null!);

        var error = await Assert.ThrowsAnyAsync<Exception>(() => service.GetSummaryAsync(new() { GroupBy = group, FromPeriod = 202601 }));
        Assert.IsType<ReachedDatabase>(error.GetBaseException());
    }

    [Fact]
    public async Task Debts_Come_With_Names()
    {
        await SeedAsync();
        Assert.Equal([new LedgerDebtResult("COP", "Maribel", "Común", 70)], await Service().GetDebtsAsync());
    }

    private static List<LedgerDebt> Find(long common, long trips, long friend, params (Guid, Guid, long)[] loans) =>
        LedgerDebts.Find(new Dictionary<Guid, long> { [Common] = common, [Trips] = trips, [Friend] = friend }, loans);

    [Fact]
    public void Loans_In_Both_Directions_Are_Netted() =>
        Assert.Equal([new LedgerDebt(Trips, Common, 60)], Find(60, -60, 0, (Common, Trips, 100), (Trips, Common, 40)));

    [Fact]
    public void A_Loan_Paid_Back_With_Adjustments_Is_Not_A_Debt()
    {
        Assert.Empty(Find(0, 0, 0, (Common, Friend, 100)));
        Assert.Equal([new LedgerDebt(Friend, Common, 25)], Find(25, 0, -25, (Common, Friend, 100)));
    }

    [Fact]
    public void A_Debt_Without_The_Other_Account_Is_Still_Listed()
    {
        Assert.Equal([new LedgerDebt(null, Trips, 80)], Find(0, 80, 0));
        Assert.Equal([new LedgerDebt(Friend, null, 80)], Find(0, 0, -80));
        // Same amount on both sides: it is one debt.
        Assert.Equal([new LedgerDebt(Friend, Common, 80)], Find(80, 0, -80));
    }

    [Fact]
    public void Debts_Always_Add_Up_To_The_Balances()
    {
        var debts = Find(-50, 90, -10, (Trips, Common, 70), (Common, Friend, 30));
        long Net(Guid id) => debts.Where(d => d.Creditor == id).Sum(d => d.Amount) - debts.Where(d => d.Debtor == id).Sum(d => d.Amount);
        Assert.Equal((-50, 90, -10), (Net(Common), Net(Trips), Net(Friend)));
    }
}
