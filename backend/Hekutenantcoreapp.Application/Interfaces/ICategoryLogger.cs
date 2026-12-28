using Hekutenantcoreapp.Domain.Enums;

namespace Hekutenantcoreapp.Application.Interfaces;

// The one entry point Application/Infrastructure code uses to emit a categorized log line (Http/
// Database/Security/Integration/Business/System). Kept in Application (not Infrastructure) so
// Application-layer services can take a dependency on it without Application depending on
// Infrastructure.
public interface ICategoryLogger
{
    void Log(LogCategory category, LogLevel level, string message, Exception? exception = null);
}
