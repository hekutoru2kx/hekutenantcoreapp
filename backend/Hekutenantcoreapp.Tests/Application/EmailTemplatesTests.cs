using System.Globalization;
using System.Reflection;
using Hekutenantcoreapp.Application.Resources;
using Hekutenantcoreapp.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace Hekutenantcoreapp.Tests.Application;

public class EmailTemplatesTests
{
    private const string Typed = "<a href=\"https://x.test\">Ana & Co</a>";
    private const string Url = "https://app.test/page?a=1&b=2";

    // Every email, also the ones added later.
    public static TheoryData<string> Emails()
    {
        var names = new TheoryData<string>();
        foreach (var method in Methods()) names.Add(method.Name);
        return names;
    }

    private static IEnumerable<MethodInfo> Methods() =>
        typeof(EmailTemplates).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

    [Theory]
    [MemberData(nameof(Emails))]
    public void What_People_Type_Never_Becomes_Html(string email)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("es");
        var localizer = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider()
            .GetRequiredService<IStringLocalizer<Messages>>();
        var method = Methods().Single(m => m.Name == email);
        var values = method.GetParameters().Select(Value).ToArray();

        var (_, body) = ((string Subject, string Body))method.Invoke(new EmailTemplates(localizer), values)!;

        Assert.DoesNotContain("<a href=\"https://x.test\"", body);
        // Shown as it was typed. Welcome-like texts may leave a value out, but never all of them.
        Assert.Contains("&lt;a href=", body);
    }

    private static object? Value(ParameterInfo parameter) => parameter.ParameterType switch
    {
        var t when t == typeof(string) => parameter.Name!.EndsWith("url", StringComparison.OrdinalIgnoreCase) ? Url : Typed,
        var t when t == typeof(DateTime) => new DateTime(2027, 1, 11, 18, 0, 0),
        var t => Activator.CreateInstance(t)
    };
}
