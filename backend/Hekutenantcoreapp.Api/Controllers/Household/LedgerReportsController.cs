using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hekutenantcoreapp.Api.Controllers.Household;

[Route("api/household/ledger/reports")]
[Authorize(Policy = nameof(LedgerPermission) + "." + nameof(LedgerPermission.Read))]
public class LedgerReportsController(ILedgerReportService service, ICategoryLogger categoryLogger)
    : HouseholdControllerBase(categoryLogger)
{
    [HttpGet("summary")]
    public Task<IActionResult> GetSummary([FromQuery] LedgerReportQuery query) => RunAsync(() => service.GetSummaryAsync(query));

    [HttpGet("debts")]
    public Task<IActionResult> GetDebts() => RunAsync(service.GetDebtsAsync);
}
