using System.Globalization;
using Hekutenantcoreapp.Domain.Constants;
using Xunit;

namespace Hekutenantcoreapp.Tests.Domain;

public class SupportedLanguagesTests
{
    [Theory]
    [InlineData("en", "en")]
    [InlineData("es", "es")]
    [InlineData("fr", "es")]
    [InlineData("", "es")]
    [InlineData(null, "es")]
    public void Normalize_Falls_Back_To_Spanish(string? language, string expected) =>
        Assert.Equal(expected, SupportedLanguages.Normalize(language));

    [Theory]
    [InlineData("en-US", "en")]
    [InlineData("es-CO", "es")]
    public void OfCurrentRequest_Ignores_The_Region(string culture, string expected)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        Assert.Equal(expected, SupportedLanguages.OfCurrentRequest());
    }
}
