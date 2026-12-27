using Hekutenantcoreapp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using System.Globalization;

namespace Hekutenantcoreapp.Api.Middleware;

// Fallback only: the frontend sends the language currently on screen as Accept-Language, and that
// must win, or a Spanish screen shows English messages (accounts start with "en" as preference).
// The saved preference applies to requests that name no supported language.
public class UserLanguageMiddleware
{
    private readonly RequestDelegate _next;

    public UserLanguageMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, UserManager<ApplicationUser> userManager)
    {
        // Provider is null when UseRequestLocalization found no supported language and used its default.
        var requestNamesLanguage = context.Features.Get<IRequestCultureFeature>()?.Provider != null;
        if (!requestNamesLanguage && context.User.Identity?.IsAuthenticated == true)
        {
            var user = await userManager.GetUserAsync(context.User);
            if (user != null && !string.IsNullOrEmpty(user.PreferredLanguage))
            {
                var culture = new CultureInfo(user.PreferredLanguage);
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;
            }
        }

        await _next(context);
    }
}