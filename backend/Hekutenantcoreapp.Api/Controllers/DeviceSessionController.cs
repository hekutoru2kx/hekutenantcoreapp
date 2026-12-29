using System.Security.Claims;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hekutenantcoreapp.Api.Controllers;

// The phones where the current user stays signed in.
[ApiController]
[Route("api/user/devices")]
[Authorize]
public class DeviceSessionController(IDeviceSessionService service, ICategoryLogger categoryLogger) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(await service.GetActiveAsync(UserId));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Revoke(Guid id)
    {
        try
        {
            await service.RevokeAsync(UserId, id);
            return Ok();
        }
        catch (Exception ex)
        {
            categoryLogger.LogCaught(nameof(DeviceSessionController), ex);
            return BadRequest(this.UserMessage(ex));
        }
    }
}
