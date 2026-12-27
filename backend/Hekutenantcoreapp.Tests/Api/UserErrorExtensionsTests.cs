using System.Globalization;
using Hekutenantcoreapp.Api;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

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
        Assert.Equal("Ya existe", MessageFor(new SaveFailedException("Ya existe", new Exception()), "es"));
    }
}
