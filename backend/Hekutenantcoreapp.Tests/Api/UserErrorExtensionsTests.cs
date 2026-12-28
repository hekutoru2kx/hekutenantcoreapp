using System.Globalization;
using Hekutenantcoreapp.Api;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;
using LogLevel = Hekutenantcoreapp.Domain.Enums.LogLevel;

namespace Hekutenantcoreapp.Tests.Api;

public class UserErrorExtensionsTests
{
    private class AnyController : ControllerBase;

    private static string MessageFor(Exception exception, string language)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(language);
        var services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
        var controller = new AnyController
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } }
        };
        return controller.UserMessage(exception);
    }

    [Theory]
    [InlineData("es", "Ocurrió un error inesperado. Inténtalo de nuevo; si continúa, contacta al administrador.")]
    [InlineData("en", "Something went wrong. Try again, and contact the administrator if it continues.")]
    public void A_Technical_Error_Is_Replaced_By_A_Translated_Message(string language, string expected) =>
        Assert.Equal(expected, MessageFor(new InvalidOperationException("Sequence contains no elements"), language));

    [Fact]
    public void Messages_Written_For_The_User_Are_Kept()
    {
        Assert.Equal("Usuario no encontrado", MessageFor(new UserMessageException("Usuario no encontrado"), "es"));
        Assert.Equal("Ya existe", MessageFor(new SaveFailedException("Ya existe", new Exception(), isDuplicate: true), "es"));
    }

    public static TheoryData<Exception, LogLevel, string> CaughtExceptions => new()
    {
        { new UserMessageException("Contraseña incorrecta"), LogLevel.Warning, "Request rejected in AnyController" },
        { new SaveFailedException("Ya existe", new Exception(), isDuplicate: true), LogLevel.Warning, "Request rejected in AnyController" },
        { new SaveFailedException("No se pudo guardar", new Exception(), isDuplicate: false), LogLevel.Error, "Unhandled exception in AnyController" },
        { new InvalidOperationException("Sequence contains no elements"), LogLevel.Error, "Unhandled exception in AnyController" }
    };

    [Theory]
    [MemberData(nameof(CaughtExceptions))]
    public void Only_Real_Failures_Are_Logged_As_Errors(Exception exception, LogLevel level, string message)
    {
        var logger = new Mock<ICategoryLogger>();

        logger.Object.LogCaught(nameof(AnyController), exception);

        logger.Verify(l => l.Log(LogCategory.Http, level, message, exception), Times.Once);
        logger.VerifyNoOtherCalls();
    }
}
