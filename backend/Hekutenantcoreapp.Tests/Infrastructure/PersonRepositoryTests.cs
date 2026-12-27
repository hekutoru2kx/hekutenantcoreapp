using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Application.Resources;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Logging;
using Hekutenantcoreapp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Moq;
using System.Security.Claims;
using Xunit;

namespace Hekutenantcoreapp.Tests.Infrastructure;

// Narrowly scoped to GetAllPersonsAsync (the new unpaged export method) — PersonRepository has
// no pre-existing test file to extend, and backfilling coverage for its other, unrelated
// pre-existing methods is out of scope here.
public class PersonRepositoryTests
{
    private static HekutenantcoreappDbContext CreateContext(string dbName, int tenantId = 1)
    {
        var options = new DbContextOptionsBuilder<HekutenantcoreappDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, "seed-user"), new Claim("tenant_id", tenantId.ToString()) },
                    "TestAuth"))
            }
        };

        return new HekutenantcoreappDbContext(options, accessor, NullCategoryLogger.Instance);
    }

    private static PersonRepository CreateRepository(HekutenantcoreappDbContext context, int? exportMaxRows = null) =>
        new(context, Mock.Of<IStringLocalizer<Messages>>(), new ExportSettings(exportMaxRows));

    [Fact]
    public async Task GetAllPersonsAsync_Returns_Every_Matching_Row_Unpaged()
    {
        const string dbName = nameof(GetAllPersonsAsync_Returns_Every_Matching_Row_Unpaged);
        await using (var seedContext = CreateContext(dbName))
        {
            seedContext.Persons.AddRange(
                new Person { FirstName = "Alice", LastName = "Anders" },
                new Person { FirstName = "Bob", LastName = "Baker" },
                new Person { FirstName = "Carla", LastName = "Cruz" });
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateContext(dbName);
        var repository = CreateRepository(context);

        var result = await repository.GetAllPersonsAsync(search: null, sortBy: "lastname", sortDirection: "desc", countryId: null);

        Assert.Equal(["Cruz", "Baker", "Anders"], result.Select(p => p.LastName));
    }

    [Fact]
    public async Task GetAllPersonsAsync_Throws_When_Result_Exceeds_Cap()
    {
        const string dbName = nameof(GetAllPersonsAsync_Throws_When_Result_Exceeds_Cap);
        await using (var seedContext = CreateContext(dbName))
        {
            seedContext.Persons.AddRange(
                new Person { FirstName = "Alice", LastName = "Anders" },
                new Person { FirstName = "Bob", LastName = "Baker" });
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateContext(dbName);
        var repository = CreateRepository(context, exportMaxRows: 1);

        await Assert.ThrowsAsync<UserMessageException>(() => repository.GetAllPersonsAsync(null, null, null, null));
    }

    // Five people share a last name and are inserted out of Id order. Paging through them two
    // at a time must show each exactly once, in a stable order — without a unique tie-breaker
    // the order of tied rows is undefined and a row can appear on two pages or on none.
    [Theory]
    [InlineData("asc", new[] { 1, 2, 3, 4, 5 })]
    [InlineData("desc", new[] { 5, 4, 3, 2, 1 })]
    public async Task GetPersonsAsync_Pages_Through_Tied_Sort_Values_Without_Duplicates_Or_Gaps(string direction, int[] expectedIds)
    {
        var dbName = nameof(GetPersonsAsync_Pages_Through_Tied_Sort_Values_Without_Duplicates_Or_Gaps) + direction;
        await using (var seedContext = CreateContext(dbName))
        {
            foreach (var id in new[] { 4, 2, 5, 1, 3 })
                seedContext.Persons.Add(new Person { Id = id, FirstName = $"P{id}", LastName = "Same" });
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateContext(dbName);
        var repository = CreateRepository(context);

        var seen = new List<int>();
        for (var page = 1; page <= 3; page++)
        {
            var result = await repository.GetPersonsAsync(new PersonListQuery
            {
                Page = page, PageSize = 2, SortBy = "lastname", SortDirection = direction
            });
            seen.AddRange(result.Items.Select(p => p.Id));
        }

        Assert.Equal(expectedIds, seen);
    }
}
