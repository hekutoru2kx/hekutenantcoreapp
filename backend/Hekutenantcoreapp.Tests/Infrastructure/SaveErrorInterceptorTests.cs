using System.Globalization;
using Hekutenantcoreapp.Application.Resources;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace Hekutenantcoreapp.Tests.Infrastructure;

public class SaveErrorInterceptorTests
{
    private static async Task<Exception?> Fail(Exception original, string language)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(language);
        var localizer = new StringLocalizer<Messages>(
            new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance));
        var eventData = new DbContextErrorEventData(null!, null!, null!, original);
        return await Record.ExceptionAsync(() => new SaveErrorInterceptor(localizer).SaveChangesFailedAsync(eventData));
    }

    [Theory]
    [InlineData("es", "No se pudieron guardar los datos. Revisa la información e inténtalo de nuevo.")]
    [InlineData("en", "The data could not be saved. Check the information and try again.")]
    public async Task A_Failed_Save_Gets_A_Translated_Message_And_Keeps_The_Cause(string language, string expected)
    {
        var original = new DbUpdateException("technical text", new InvalidOperationException());

        var result = await Fail(original, language);

        Assert.Equal(expected, Assert.IsType<SaveFailedException>(result).Message);
        Assert.Same(original, result!.InnerException);
    }

    [Fact]
    public async Task A_Duplicate_Gets_Its_Own_Message()
    {
        var duplicate = new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation);

        var result = await Fail(new DbUpdateException("technical text", duplicate), "es");

        Assert.Equal("Ya existe un registro con esos datos.", result?.Message);
    }

    // Identity's UserStore handles this one by type; replacing it would break that.
    [Fact]
    public async Task A_Concurrency_Failure_Is_Left_Alone() =>
        Assert.Null(await Fail(new DbUpdateConcurrencyException("conflict"), "es"));
}
