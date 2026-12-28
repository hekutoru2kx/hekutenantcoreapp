using System.ComponentModel.DataAnnotations.Schema;

namespace Hekutenantcoreapp.Domain.Household.Entities;

// The household's own lists. The names are the user's text, so they are not translated.
public abstract class LedgerCatalogItem : HouseholdEntity
{
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("is_active")]
    public bool IsActive { get; set; } = true;
}

[Table("ledger_categories")]
public class LedgerCategory : LedgerCatalogItem;

// Where the money was spent.
[Table("ledger_locations")]
public class LedgerLocation : LedgerCatalogItem;

// What it was spent for: a trip, a wedding, Christmas...
[Table("ledger_events")]
public class LedgerEvent : LedgerCatalogItem;
