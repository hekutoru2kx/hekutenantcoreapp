using Microsoft.AspNetCore.Identity;

namespace Hekutenantcoreapp.Infrastructure.Identity;

// How many wrong passwords an account accepts and how long it waits then. The message InvalidCredentials says the minutes too.
public static class LoginLockout
{
    public const int MaxFailedAttempts = 5;
    public const int Minutes = 15;

    public static void Configure(IdentityOptions options)
    {
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = MaxFailedAttempts;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(Minutes);
    }
}
