using System.Text.Json.Serialization;

namespace Hekutenantcoreapp.Domain.Household.Enums;

// Accepts only the names, never numbers, so an undefined value can't be stored.
public class EnumNameConverter<TEnum>() : JsonStringEnumConverter<TEnum>(namingPolicy: null, allowIntegerValues: false)
    where TEnum : struct, Enum;

[JsonConverter(typeof(EnumNameConverter<LedgerAccountType>))]
public enum LedgerAccountType
{
    // Money set aside for a purpose (common, trips, taxes...).
    Fund,
    Investment,
    // Someone the household lends to or borrows from. It holds debts, never cash.
    Person
}

[JsonConverter(typeof(EnumNameConverter<LedgerTransactionType>))]
public enum LedgerTransactionType
{
    Income,
    Expense,
    // Moves money between two accounts for good.
    Transfer,
    // Moves money that has to be paid back.
    Loan,
    Repayment,
    // Corrects one account's cash and/or credit by hand.
    Adjustment
}

[JsonConverter(typeof(EnumNameConverter<LedgerTransactionStatus>))]
public enum LedgerTransactionStatus
{
    // Written down, but not counted in the balances yet.
    Pending,
    Confirmed
}

[JsonConverter(typeof(EnumNameConverter<LedgerPeriodStatus>))]
public enum LedgerPeriodStatus
{
    Open,
    Closed
}

public enum LedgerCatalog
{
    Categories,
    Locations,
    Events
}
