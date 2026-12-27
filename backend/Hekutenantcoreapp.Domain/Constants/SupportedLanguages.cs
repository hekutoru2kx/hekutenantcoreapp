using System.Globalization;

namespace Hekutenantcoreapp.Domain.Constants;

public static class SupportedLanguages
{
    public const string Default = "es";

    public static readonly string[] All = ["es", "en"];

    public static string Normalize(string? language) => All.Contains(language) ? language! : Default;

    // The language of the screen that sent this request (its Accept-Language). New accounts start
    // with it, so signing in doesn't switch someone who registered in English to Spanish.
    public static string OfCurrentRequest() => Normalize(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
}
