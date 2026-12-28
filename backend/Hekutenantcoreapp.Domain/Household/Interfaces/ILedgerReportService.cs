using Hekutenantcoreapp.Domain.Household.Models;

namespace Hekutenantcoreapp.Domain.Household.Interfaces;

public interface ILedgerReportService
{
    Task<LedgerReportResult> GetSummaryAsync(LedgerReportQuery query);
    Task<IReadOnlyList<LedgerDebtResult>> GetDebtsAsync();
}
