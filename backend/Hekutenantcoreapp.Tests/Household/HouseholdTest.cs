using System.Security.Claims;
using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Moq;

namespace Hekutenantcoreapp.Tests.Household;

internal static class HouseholdTest
{
    // A message is its own key here, so a test can tell the errors apart.
    public static readonly IStringLocalizer<HouseholdMessages> Localizer = CreateLocalizer();

    private static IStringLocalizer<HouseholdMessages> CreateLocalizer()
    {
        var mock = new Mock<IStringLocalizer<HouseholdMessages>>();
        mock.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedString(key, key));
        mock.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string key, object[] _) => new LocalizedString(key, key));
        return mock.Object;
    }

    // A request by someone who is working in this household. Null: no household chosen yet.
    public static IHttpContextAccessor RequestFrom(int? tenantId, string userId = "user")
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, userId)];
        if (tenantId is { } id) claims.Add(new("tenant_id", id.ToString()));
        return new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) }
        };
    }

    public static HekutenantcoreappDbContext CreateContext(string database, int? tenantId = 1)
    {
        var context = new HekutenantcoreappDbContext(
            new DbContextOptionsBuilder<HekutenantcoreappDbContext>().UseInMemoryDatabase(database).Options,
            RequestFrom(tenantId), NullCategoryLogger.Instance);
        context.Database.EnsureCreated();
        return context;
    }
}
