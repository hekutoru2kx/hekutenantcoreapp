using Hekutenantcoreapp.Domain.Constants;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Logging;
using Hekutenantcoreapp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Xunit;

namespace Hekutenantcoreapp.Tests.Infrastructure;

public class ContentRepositoryTests
{
    private static HekutenantcoreappDbContext CreateContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<HekutenantcoreappDbContext>().UseInMemoryDatabase(dbName).Options;
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, "seed-user"), new Claim("tenant_id", "1") },
                    "TestAuth"))
            }
        };
        return new HekutenantcoreappDbContext(options, accessor, NullCategoryLogger.Instance);
    }

    private static StoredFile File(string blobName) => new()
    {
        Container = "test", BlobName = blobName, OriginalFileName = blobName, ContentType = "image/png", Sha256 = blobName
    };

    private static async Task<(ContentItem Item, StoredFile? ReplacedFile)> Upload(string dbName, string blobName)
    {
        await using var context = CreateContext(dbName);
        return await new ContentRepository(context).UpsertFileSlotAsync(
            ContentOwnerTypes.Person, 1, ContentSlots.ProfilePicture, File(blobName), ContentKind.Image, "Picture");
    }

    // The Id is the picture's URL: if a replacement kept it, browsers would go on showing the
    // cached old picture and the frontend would not notice the change.
    [Fact]
    public async Task UpsertFileSlotAsync_Gives_A_Replacement_A_New_Id_And_Leaves_One_Item()
    {
        const string dbName = nameof(UpsertFileSlotAsync_Gives_A_Replacement_A_New_Id_And_Leaves_One_Item);
        var first = await Upload(dbName, "old.png");
        var second = await Upload(dbName, "new.png");

        Assert.Null(first.ReplacedFile);
        Assert.Equal("old.png", second.ReplacedFile?.BlobName);
        Assert.NotEqual(first.Item.Id, second.Item.Id);

        await using var context = CreateContext(dbName);
        var item = Assert.Single(await context.ContentItems.Include(c => c.StoredFile).ToListAsync());
        Assert.Equal(second.Item.Id, item.Id);
        Assert.Equal("new.png", item.StoredFile?.BlobName);
        Assert.Single(await context.StoredFiles.ToListAsync());
    }
}
