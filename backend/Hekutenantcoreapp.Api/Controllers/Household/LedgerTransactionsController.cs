using System.Security.Claims;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hekutenantcoreapp.Api.Controllers.Household;

[Route("api/household/ledger")]
[Authorize(Policy = nameof(LedgerPermission) + "." + nameof(LedgerPermission.Read))]
public class LedgerTransactionsController(ILedgerTransactionService service, ICategoryLogger categoryLogger)
    : HouseholdControllerBase(categoryLogger)
{
    [HttpGet("options")]
    public Task<IActionResult> GetOptions() =>
        RunAsync(() => service.GetOptionsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ""));

    [HttpGet("transactions")]
    public Task<IActionResult> GetPage([FromQuery] LedgerTransactionQuery query) => RunAsync(() => service.GetPageAsync(query));

    [HttpGet("transactions/{id:guid}")]
    public async Task<IActionResult> GetById(Guid id) =>
        await service.GetByIdAsync(id) is { } transaction ? Ok(transaction) : NotFound();

    [HttpPost("transactions")]
    [Authorize(Policy = nameof(LedgerPermission) + "." + nameof(LedgerPermission.Create))]
    public Task<IActionResult> Create(SaveLedgerTransactionRequest request) => RunAsync(() => service.CreateAsync(request));

    [HttpPut("transactions/{id:guid}")]
    [Authorize(Policy = nameof(LedgerPermission) + "." + nameof(LedgerPermission.Update))]
    public Task<IActionResult> Update(Guid id, SaveLedgerTransactionRequest request) => RunAsync(() => service.UpdateAsync(id, request));

    [HttpDelete("transactions/{id:guid}")]
    [Authorize(Policy = nameof(LedgerPermission) + "." + nameof(LedgerPermission.Delete))]
    public Task<IActionResult> Delete(Guid id, [FromQuery] int version) => RunAsync(() => service.DeleteAsync(id, version));
}
