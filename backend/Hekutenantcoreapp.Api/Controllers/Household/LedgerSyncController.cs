using System.Security.Claims;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Domain.Household.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Hekutenantcoreapp.Api.Controllers.Household;

public class LedgerSyncPushRequest
{
    // Not validated here, because one bad change would refuse the whole request and the phone could
    // never send the rest. The service checks them one by one.
    [ValidateNever] public List<LedgerSyncChange> Changes { get; set; } = [];
}

// For the mobile app. The permission of each change sent is checked one by one by the service.
[Route("api/household/ledger/sync")]
[Authorize(Policy = nameof(LedgerPermission) + "." + nameof(LedgerPermission.Read))]
public class LedgerSyncController(ILedgerSyncService service, ICategoryLogger categoryLogger) : HouseholdControllerBase(categoryLogger)
{
    private const int MaxChanges = 200;

    [HttpGet("changes")]
    public Task<IActionResult> GetChanges([FromQuery] long after = 0, [FromQuery] int limit = 500) =>
        RunAsync(() => service.GetChangesAsync(after, limit, User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ""));

    [HttpPost("changes")]
    public async Task<IActionResult> Send(LedgerSyncPushRequest request)
    {
        if (request.Changes is null || request.Changes.Count > MaxChanges || request.Changes.Contains(null!)) return BadRequest();

        return await RunAsync(() => service.ApplyAsync(request.Changes, p => User.HasClaim(nameof(LedgerPermission), p.ToString())));
    }

    // 400 means "don't send this again", so a problem of the server must not look like one.
    protected override IActionResult Failed(Exception ex)
    {
        var result = base.Failed(ex);
        return ex is UserMessageException ? result : StatusCode(StatusCodes.Status500InternalServerError, this.UserMessage(ex));
    }
}
