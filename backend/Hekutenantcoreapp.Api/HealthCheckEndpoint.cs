namespace Hekutenantcoreapp.Api;

public static class HealthCheckEndpoint
{
    // Mapped in Program.cs; also excluded from success logging in HttpRequestLoggingMiddleware.
    // App Service's Health check and the CI smoke test must use this same path.
    public const string Path = "/health";
}
