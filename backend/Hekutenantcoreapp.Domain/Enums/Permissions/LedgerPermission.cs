namespace Hekutenantcoreapp.Domain.Enums.Permissions;

public enum LedgerPermission
{
    Create,
    Read,
    Update,
    Delete,
    // Accounts, categories, locations and events.
    ManageSetup,
    // Close and reopen periods.
    ManagePeriods
}
