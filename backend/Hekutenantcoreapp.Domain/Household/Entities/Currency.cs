using System.ComponentModel.DataAnnotations.Schema;

namespace Hekutenantcoreapp.Domain.Household.Entities;

// Fixed list, part of the migration. Screens take the currency's name from the browser.
[Table("currencies")]
public class Currency
{
    // ISO 4217 code: COP, USD...
    [Column("code")]
    public string Code { get; set; } = string.Empty;

    // How many decimals an amount has: 2 means 12345 is 123.45.
    [Column("decimal_digits")]
    public int DecimalDigits { get; set; }
}
