using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Household.Models;

namespace Hekutenantcoreapp.Domain.Household.Interfaces;

public interface ILedgerSyncService
{
    Task<LedgerSyncChangesResult> GetChangesAsync(long after, int limit, string userId);

    // Each change is saved on its own: one that fails doesn't stop the others.
    Task<IReadOnlyList<LedgerSyncChangeResult>> ApplyAsync(IReadOnlyList<LedgerSyncChange> changes, Func<LedgerPermission, bool> isAllowed);
}
