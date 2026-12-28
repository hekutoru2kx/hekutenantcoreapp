using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hekutenantcoreapp.Api.Controllers.Household;

// Accounts, the household's lists (categories, locations, events) and periods.
[Route("api/household/ledger")]
[Authorize(Policy = nameof(LedgerPermission) + "." + nameof(LedgerPermission.Read))]
public class LedgerSetupController(
    ILedgerAccountService accounts, ILedgerCatalogService catalogs, ILedgerPeriodService periods, ICategoryLogger categoryLogger)
    : HouseholdControllerBase(categoryLogger)
{
    private const string ManageSetup = nameof(LedgerPermission) + "." + nameof(LedgerPermission.ManageSetup);
    private const string ManagePeriods = nameof(LedgerPermission) + "." + nameof(LedgerPermission.ManagePeriods);

    [HttpGet("accounts")]
    public Task<IActionResult> GetAccounts() => RunAsync(accounts.GetAllAsync);

    [HttpPost("accounts")]
    [Authorize(Policy = ManageSetup)]
    public Task<IActionResult> CreateAccount(SaveLedgerAccountRequest request) => RunAsync(() => accounts.CreateAsync(request));

    [HttpPut("accounts/{id:guid}")]
    [Authorize(Policy = ManageSetup)]
    public Task<IActionResult> UpdateAccount(Guid id, SaveLedgerAccountRequest request) => RunAsync(() => accounts.UpdateAsync(id, request));

    [HttpDelete("accounts/{id:guid}")]
    [Authorize(Policy = ManageSetup)]
    public Task<IActionResult> DeleteAccount(Guid id, [FromQuery] int version) => RunAsync(() => accounts.DeleteAsync(id, version));

    [HttpGet("catalogs/{catalog}")]
    public Task<IActionResult> GetCatalog(LedgerCatalog catalog) => RunAsync(() => catalogs.GetAllAsync(catalog));

    [HttpPost("catalogs/{catalog}")]
    [Authorize(Policy = ManageSetup)]
    public Task<IActionResult> CreateCatalogItem(LedgerCatalog catalog, SaveLedgerCatalogItemRequest request) =>
        RunAsync(() => catalogs.CreateAsync(catalog, request));

    [HttpPut("catalogs/{catalog}/{id:guid}")]
    [Authorize(Policy = ManageSetup)]
    public Task<IActionResult> UpdateCatalogItem(LedgerCatalog catalog, Guid id, SaveLedgerCatalogItemRequest request) =>
        RunAsync(() => catalogs.UpdateAsync(catalog, id, request));

    [HttpDelete("catalogs/{catalog}/{id:guid}")]
    [Authorize(Policy = ManageSetup)]
    public Task<IActionResult> DeleteCatalogItem(LedgerCatalog catalog, Guid id, [FromQuery] int version) =>
        RunAsync(() => catalogs.DeleteAsync(catalog, id, version));

    [HttpGet("periods")]
    public Task<IActionResult> GetPeriods() => RunAsync(periods.GetAllAsync);

    [HttpPost("periods/{code:int}/close")]
    [Authorize(Policy = ManagePeriods)]
    public Task<IActionResult> ClosePeriod(int code) => RunAsync(() => periods.SetStatusAsync(code, LedgerPeriodStatus.Closed));

    [HttpPost("periods/{code:int}/reopen")]
    [Authorize(Policy = ManagePeriods)]
    public Task<IActionResult> ReopenPeriod(int code) => RunAsync(() => periods.SetStatusAsync(code, LedgerPeriodStatus.Open));
}
