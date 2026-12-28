using System.ComponentModel.DataAnnotations.Schema;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;

namespace Hekutenantcoreapp.Domain.Household.Entities;

[Table("ledger_accounts")]
public class LedgerAccount : HouseholdEntity
{
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("type")]
    public LedgerAccountType Type { get; set; }

    // Every amount in the account is in this currency.
    [Column("currency_code")]
    public string CurrencyCode { get; set; } = string.Empty;

    // Who a Person account belongs to, when that person is registered.
    [Column("person_id")]
    public int? PersonId { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    public Currency? Currency { get; set; }
    public Person? Person { get; set; }
}
