using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Application.Resources;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Domain.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Identity;
using Hekutenantcoreapp.Infrastructure.Logging;
using Hekutenantcoreapp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Moq;
using System.Security.Claims;
using Xunit;

namespace Hekutenantcoreapp.Tests.Infrastructure;

// Covers GetAllTenantsAsync (the unpaged export) and DeleteTenantAsync.
public class TenantRepositoryTests
{
    private static HekutenantcoreappDbContext CreateContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<HekutenantcoreappDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, "seed-user") }, "TestAuth"))
            }
        };

        return new HekutenantcoreappDbContext(options, accessor, NullCategoryLogger.Instance);
    }

    private static TenantRepository CreateRepository(HekutenantcoreappDbContext context, int? exportMaxRows = null) =>
        new(context, Localizer(), new ExportSettings(exportMaxRows),
            new ConfigurationBuilder().AddInMemoryCollection([new("DefaultTenantName", "Main")]).Build());

    // A message is its own key here, so a test can tell the errors apart.
    private static IStringLocalizer<Messages> Localizer()
    {
        var mock = new Mock<IStringLocalizer<Messages>>();
        mock.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedString(key, key));
        mock.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string key, object[] _) => new LocalizedString(key, key));
        return mock.Object;
    }

    // Tenant 1 is the one to delete: deactivated, with a member and their role. Tenant 2 stays.
    private static async Task SeedForDeletionAsync(string dbName, Action<HekutenantcoreappDbContext, Tenant>? change = null)
    {
        await using var context = CreateContext(dbName);
        var tenant = new Tenant { Id = 1, Name = "Misspelled", TenantType = TenantType.Standard, IsActive = false };
        context.Tenants.AddRange(tenant, new Tenant { Id = 2, Name = "Main", TenantType = TenantType.Standard, IsActive = false });
        context.Users.Add(new ApplicationUser { Id = "ana", UserName = "ana", DefaultTenantId = 1 });
        foreach (var id in new[] { 1, 2 })
        {
            context.TenantMemberships.Add(new TenantMembership { TenantId = id, UserId = "ana", Status = TenantMembershipStatus.Active });
            context.UserTenantRoles.Add(new UserTenantRole { TenantId = id, UserId = "ana", RoleId = "admin" });
        }
        change?.Invoke(context, tenant);
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task DeleteTenantAsync_Removes_An_Empty_Tenant_And_Its_Members_Only()
    {
        const string dbName = nameof(DeleteTenantAsync_Removes_An_Empty_Tenant_And_Its_Members_Only);
        await SeedForDeletionAsync(dbName);

        await using (var context = CreateContext(dbName))
            await CreateRepository(context).DeleteTenantAsync(1);

        await using var after = CreateContext(dbName);
        Assert.Equal(2, Assert.Single(after.Tenants).Id);
        Assert.Equal(2, Assert.Single(after.TenantMemberships.IgnoreQueryFilters()).TenantId);
        Assert.Equal(2, Assert.Single(after.UserTenantRoles.IgnoreQueryFilters()).TenantId);
        Assert.Null(Assert.Single(after.Users).DefaultTenantId);
    }

    [Theory]
    [InlineData("TenantDeleteActive")]
    [InlineData("TenantDeleteDefault")]
    [InlineData("TenantDeleteHasData")]
    public async Task DeleteTenantAsync_Refuses_And_Keeps_Everything(string reason)
    {
        var dbName = nameof(DeleteTenantAsync_Refuses_And_Keeps_Everything) + reason;
        await SeedForDeletionAsync(dbName, (context, tenant) =>
        {
            if (reason == "TenantDeleteActive") tenant.IsActive = true;
            if (reason == "TenantDeleteDefault") context.MultiTenantSettings.Add(new MultiTenantSettings { DefaultTenantId = 1 });
            if (reason == "TenantDeleteHasData") context.Employees.Add(new Employee { TenantId = 1, UserId = "ana" });
        });

        await using var context = CreateContext(dbName);
        var error = await Assert.ThrowsAsync<UserMessageException>(() => CreateRepository(context).DeleteTenantAsync(1));

        Assert.Equal(reason, error.Message);
        Assert.Equal(2, await context.TenantMemberships.IgnoreQueryFilters().CountAsync());
        Assert.Equal(2, await context.Tenants.CountAsync());
    }

    // It would be created again at the next start.
    [Fact]
    public async Task DeleteTenantAsync_Refuses_The_Tenant_Of_The_Configuration()
    {
        const string dbName = nameof(DeleteTenantAsync_Refuses_The_Tenant_Of_The_Configuration);
        await SeedForDeletionAsync(dbName);

        await using var context = CreateContext(dbName);
        var error = await Assert.ThrowsAsync<UserMessageException>(() => CreateRepository(context).DeleteTenantAsync(2));
        Assert.Equal("TenantDeleteDefault", error.Message);
    }

    [Fact]
    public async Task GetAllTenantsAsync_Returns_Every_Matching_Row_Unpaged()
    {
        const string dbName = nameof(GetAllTenantsAsync_Returns_Every_Matching_Row_Unpaged);
        await using (var seedContext = CreateContext(dbName))
        {
            seedContext.Tenants.AddRange(
                new Tenant { Name = "Clinic A", TenantType = TenantType.Standard, IsActive = true },
                new Tenant { Name = "Clinic B", TenantType = TenantType.Standard, IsActive = true },
                new Tenant { Name = "Clinic C", TenantType = TenantType.Standard, IsActive = true });
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateContext(dbName);
        var repository = CreateRepository(context);

        var result = await repository.GetAllTenantsAsync(search: null, sortBy: "name", sortDirection: "desc");

        Assert.Equal(["Clinic C", "Clinic B", "Clinic A"], result.Select(t => t.Name));
    }

    [Fact]
    public async Task GetAllTenantsAsync_Filters_By_Search()
    {
        const string dbName = nameof(GetAllTenantsAsync_Filters_By_Search);
        await using (var seedContext = CreateContext(dbName))
        {
            seedContext.Tenants.AddRange(
                new Tenant { Name = "Northside Clinic", TenantType = TenantType.Standard, IsActive = true },
                new Tenant { Name = "Southside Co", TenantType = TenantType.Enterprise, IsActive = true });
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateContext(dbName);
        var repository = CreateRepository(context);

        var result = await repository.GetAllTenantsAsync(search: "north", sortBy: null, sortDirection: null);

        Assert.Equal("Northside Clinic", Assert.Single(result).Name);
    }

    [Fact]
    public async Task GetAllTenantsAsync_Throws_When_Result_Exceeds_Cap()
    {
        const string dbName = nameof(GetAllTenantsAsync_Throws_When_Result_Exceeds_Cap);
        await using (var seedContext = CreateContext(dbName))
        {
            seedContext.Tenants.AddRange(
                new Tenant { Name = "Clinic A", TenantType = TenantType.Standard, IsActive = true },
                new Tenant { Name = "Clinic B", TenantType = TenantType.Standard, IsActive = true });
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateContext(dbName);
        var repository = CreateRepository(context, exportMaxRows: 1);

        await Assert.ThrowsAsync<UserMessageException>(() => repository.GetAllTenantsAsync(null, null, null));
    }

    [Fact]
    public async Task GetAllTenantsAsync_Does_Not_Throw_When_Cap_Is_Null()
    {
        const string dbName = nameof(GetAllTenantsAsync_Does_Not_Throw_When_Cap_Is_Null);
        await using (var seedContext = CreateContext(dbName))
        {
            seedContext.Tenants.AddRange(
                new Tenant { Name = "Clinic A", TenantType = TenantType.Standard, IsActive = true },
                new Tenant { Name = "Clinic B", TenantType = TenantType.Standard, IsActive = true });
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateContext(dbName);
        var repository = CreateRepository(context, exportMaxRows: null);

        var result = await repository.GetAllTenantsAsync(null, null, null);
        Assert.Equal(2, result.Count);
    }
}
