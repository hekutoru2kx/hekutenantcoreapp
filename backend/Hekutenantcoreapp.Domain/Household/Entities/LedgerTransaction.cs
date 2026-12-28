using System.ComponentModel.DataAnnotations.Schema;
using Hekutenantcoreapp.Domain.Common;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;

namespace Hekutenantcoreapp.Domain.Household.Entities;

// What happened. The amounts are in its entries: one per account touched, always saved together.
[Table("ledger_transactions")]
public class LedgerTransaction : HouseholdEntity
{
    [Column("type")]
    public LedgerTransactionType Type { get; set; }

    [Column("status")]
    public LedgerTransactionStatus Status { get; set; }

    [Column("date")]
    public DateOnly Date { get; set; }

    // The month it counts for (202612), chosen by the user: often not the month of the date.
    [Column("period_code")]
    public int PeriodCode { get; set; }

    [Column("description")]
    public string Description { get; set; } = string.Empty;

    [Column("comments")]
    public string? Comments { get; set; }

    // Who did it. A person, not a user, so someone without an account can be chosen.
    [Column("actor_person_id")]
    public int? ActorPersonId { get; set; }

    [Column("category_id")]
    public Guid? CategoryId { get; set; }

    [Column("location_id")]
    public Guid? LocationId { get; set; }

    [Column("event_id")]
    public Guid? EventId { get; set; }

    public Person? ActorPerson { get; set; }
    public LedgerCategory? Category { get; set; }
    public LedgerLocation? Location { get; set; }
    public LedgerEvent? Event { get; set; }
    public List<LedgerEntry> Entries { get; set; } = [];
}

// The effect of a transaction on one account. Amounts are whole minor units (cents): SQLite and
// JavaScript have no exact decimal type.
[Table("ledger_entries")]
public class LedgerEntry : ITenantScoped
{
    [Column("id")]
    public Guid Id { get; set; }

    [Column("tenant_id")]
    public int TenantId { get; set; }

    [Column("transaction_id")]
    public Guid TransactionId { get; set; }

    [Column("account_id")]
    public Guid AccountId { get; set; }

    // 0 = the account the user picked first (where money comes from), 1 = the other account.
    [Column("position")]
    public int Position { get; set; }

    // Money that entered (+) or left (-) the account.
    [Column("cash")]
    public long Cash { get; set; }

    // What others now owe the account (+) or the account owes others (-).
    [Column("credit")]
    public long Credit { get; set; }

    public LedgerTransaction? Transaction { get; set; }
    public LedgerAccount? Account { get; set; }
}
