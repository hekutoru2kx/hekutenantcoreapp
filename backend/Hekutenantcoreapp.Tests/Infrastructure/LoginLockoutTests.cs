using Hekutenantcoreapp.Application.Resources;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Identity;
using Hekutenantcoreapp.Infrastructure.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using Xunit;

namespace Hekutenantcoreapp.Tests.Infrastructure;

public class LoginLockoutTests
{
    private const string Email = "ana@example.com";
    private const string Password = "Correct#2026";

    private readonly UserManager<ApplicationUser> _users;
    private readonly UserRepository _repository;

    public LoginLockoutTests()
    {
        var options = new DbContextOptionsBuilder<HekutenantcoreappDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var context = new HekutenantcoreappDbContext(options, new HttpContextAccessor(), NullCategoryLogger.Instance);
        var services = new ServiceCollection().AddLogging().AddSingleton(context);
        services.AddIdentityCore<ApplicationUser>(LoginLockout.Configure).AddEntityFrameworkStores<HekutenantcoreappDbContext>();
        _users = services.BuildServiceProvider().GetRequiredService<UserManager<ApplicationUser>>();
        _repository = new UserRepository(_users, Mock.Of<IStringLocalizer<Messages>>(), context);
    }

    private async Task<ApplicationUser> AnaAsync()
    {
        var ana = new ApplicationUser { UserName = "ana", Email = Email, IsActive = true };
        Assert.True((await _users.CreateAsync(ana, Password)).Succeeded);
        return ana;
    }

    private async Task FailAsync(int times)
    {
        for (var i = 0; i < times; i++) Assert.Null(await _repository.ValidateUserAsync(Email, "wrong"));
    }

    [Fact]
    public async Task After_Five_Wrong_Passwords_Not_Even_The_Right_One_Enters_For_15_Minutes()
    {
        var ana = await AnaAsync();

        await FailAsync(5);

        Assert.Null(await _repository.ValidateUserAsync(Email, Password));
        Assert.InRange(ana.LockoutEnd!.Value - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task After_The_Wait_The_Right_Password_Enters()
    {
        var ana = await AnaAsync();
        await FailAsync(5);
        await _users.SetLockoutEndDateAsync(ana, DateTimeOffset.UtcNow.AddSeconds(-1));

        Assert.Equal(ana.Id, await _repository.ValidateUserAsync(Email, Password));
    }

    [Fact]
    public async Task Entering_Starts_The_Count_Again()
    {
        var ana = await AnaAsync();

        await FailAsync(4);
        Assert.Equal(ana.Id, await _repository.ValidateUserAsync(Email, Password));
        await FailAsync(4);

        Assert.Equal(ana.Id, await _repository.ValidateUserAsync(Email, Password));
    }
}
