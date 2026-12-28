using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Application.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Localization;
using Npgsql;

namespace Hekutenantcoreapp.Infrastructure.Data;

// Controllers show this message to the user, and EF Core's own message for a failed save is
// technical and always in English ("An error occurred while saving the entity changes..."). This
// replaces it with a translated one. The original stays as the InnerException, so logs keep the
// real cause. Concurrency failures are left alone: ASP.NET Identity catches those itself.
public class SaveErrorInterceptor : SaveChangesInterceptor
{
    private readonly IStringLocalizer<Messages> _localizer;

    public SaveErrorInterceptor(IStringLocalizer<Messages> localizer)
    {
        _localizer = localizer;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => ThrowTranslated(eventData.Exception);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ThrowTranslated(eventData.Exception);
        return Task.CompletedTask;
    }

    private void ThrowTranslated(Exception exception)
    {
        if (exception is not DbUpdateException failure || failure is DbUpdateConcurrencyException) return;

        var isDuplicate = failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
        throw new SaveFailedException(_localizer[isDuplicate ? "SaveFailedDuplicate" : "SaveFailed"], failure, isDuplicate);
    }
}

// Still a DbUpdateException, so code that catches a failed save by type keeps working.
public class SaveFailedException : DbUpdateException, IUserMessageException
{
    public SaveFailedException(string message, Exception cause, bool isDuplicate) : base(message, cause)
    {
        IsDuplicate = isDuplicate;
    }

    public bool IsDuplicate { get; }
}
