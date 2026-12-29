using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Household;
using Microsoft.AspNetCore.Mvc;

namespace Hekutenantcoreapp.Api.Controllers.Household;

[ApiController]
public abstract class HouseholdControllerBase(ICategoryLogger categoryLogger) : ControllerBase
{
    protected async Task<IActionResult> RunAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return Ok(await action());
        }
        catch (Exception ex)
        {
            return Failed(ex);
        }
    }

    protected async Task<IActionResult> RunAsync(Func<Task> action)
    {
        try
        {
            await action();
            return Ok();
        }
        catch (Exception ex)
        {
            return Failed(ex);
        }
    }

    protected virtual IActionResult Failed(Exception ex)
    {
        categoryLogger.LogCaught(GetType().Name, ex);
        return ex is LedgerConflictException ? Conflict(ex.Message) : BadRequest(this.UserMessage(ex));
    }
}
