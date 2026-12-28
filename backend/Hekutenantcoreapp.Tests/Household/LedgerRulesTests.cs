using Hekutenantcoreapp.Domain.Household;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Xunit;

namespace Hekutenantcoreapp.Tests.Household;

public class LedgerRulesTests
{
    private static LedgerAccount Account(LedgerAccountType type = LedgerAccountType.Fund, string currency = "COP") =>
        new() { Id = Guid.NewGuid(), Name = "x", Type = type, CurrencyCode = currency };

    private static (long Cash, long Credit)[] Entries(LedgerTransactionType type, LedgerAccount source, LedgerAccount? target, long amount, long credit = 0) =>
        LedgerRules.CreateEntries(type, source, target, amount, credit).Select(e => (e.Cash, e.Credit)).ToArray();

    [Fact]
    public void Income_And_Expense_Touch_One_Account()
    {
        Assert.Equal([(500L, 0L)], Entries(LedgerTransactionType.Income, Account(), null, 500));
        Assert.Equal([(-500L, 0L)], Entries(LedgerTransactionType.Expense, Account(), null, 500));
    }

    [Fact]
    public void Transfer_Moves_Cash_And_Creates_No_Debt() =>
        Assert.Equal([(-500L, 0L), (500L, 0L)], Entries(LedgerTransactionType.Transfer, Account(), Account(), 500));

    [Fact]
    public void A_Repaid_Loan_Leaves_Both_Accounts_At_Zero()
    {
        var trips = Account();
        var taxes = Account();

        Assert.Equal([(-500L, 500L), (500L, -500L)], Entries(LedgerTransactionType.Loan, trips, taxes, 500));

        var all = LedgerRules.CreateEntries(LedgerTransactionType.Loan, trips, taxes, 500, 0)
            .Concat(LedgerRules.CreateEntries(LedgerTransactionType.Repayment, taxes, trips, 500, 0)).ToList();
        foreach (var account in new[] { trips, taxes })
        {
            Assert.Equal(0, all.Where(e => e.AccountId == account.Id).Sum(e => e.Cash));
            Assert.Equal(0, all.Where(e => e.AccountId == account.Id).Sum(e => e.Credit));
        }
    }

    [Fact]
    public void A_Person_Account_Records_The_Debt_But_No_Cash() =>
        Assert.Equal([(0L, 500L), (500L, -500L)],
            Entries(LedgerTransactionType.Loan, Account(LedgerAccountType.Person), Account(), 500));

    [Theory]
    [InlineData(LedgerTransactionType.Expense, 0, 0, "AmountNotPositive")]
    [InlineData(LedgerTransactionType.Expense, -5, 0, "AmountNotPositive")]
    [InlineData(LedgerTransactionType.Expense, long.MaxValue, 0, "AmountTooLarge")]
    [InlineData(LedgerTransactionType.Adjustment, long.MinValue, 0, "AmountTooLarge")]
    [InlineData(LedgerTransactionType.Adjustment, 0, 0, "AdjustmentEmpty")]
    [InlineData(LedgerTransactionType.Adjustment, -5, 0, null)]
    [InlineData(LedgerTransactionType.Adjustment, 0, -5, null)]
    [InlineData(LedgerTransactionType.Expense, 5, 0, null)]
    public void Checks_The_Amounts(LedgerTransactionType type, long amount, long credit, string? expected) =>
        Assert.Equal(expected, LedgerRules.FindProblem(type, Account(), null, amount, credit));

    [Fact]
    public void Checks_The_Accounts()
    {
        var fund = Account();
        var person = Account(LedgerAccountType.Person);

        Assert.Equal("TargetAccountRequired", LedgerRules.FindProblem(LedgerTransactionType.Transfer, fund, null, 5, 0));
        Assert.Equal("SameAccount", LedgerRules.FindProblem(LedgerTransactionType.Transfer, fund, fund, 5, 0));
        Assert.Equal("CurrencyMismatch", LedgerRules.FindProblem(LedgerTransactionType.Transfer, fund, Account(currency: "USD"), 5, 0));
        Assert.Equal("PersonAccountOnlyDebts", LedgerRules.FindProblem(LedgerTransactionType.Transfer, fund, person, 5, 0));
        Assert.Equal("PersonAccountOnlyDebts", LedgerRules.FindProblem(LedgerTransactionType.Expense, person, null, 5, 0));
        Assert.Equal("PersonAccountHasNoCash", LedgerRules.FindProblem(LedgerTransactionType.Adjustment, person, null, 5, 0));
        Assert.Null(LedgerRules.FindProblem(LedgerTransactionType.Loan, person, fund, 5, 0));
    }

    [Theory]
    [InlineData(202612, true)]
    [InlineData(202613, false)]
    [InlineData(202600, false)]
    [InlineData(20601, false)]
    [InlineData(-202612, false)]
    public void Checks_The_Period(int code, bool expected) => Assert.Equal(expected, LedgerRules.IsValidPeriod(code));
}
