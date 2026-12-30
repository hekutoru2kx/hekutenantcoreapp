using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Application.Resources;
using Hekutenantcoreapp.Application.Services;
using Hekutenantcoreapp.Domain.Enums.Permissions;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Domain.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Identity;
using Hekutenantcoreapp.Infrastructure.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Moq;
using System.Security.Claims;
using Xunit;

namespace Hekutenantcoreapp.Tests.Services;

// The Admin of a tenant gives roles to its employees: none of them may reach beyond the tenant.
public class EmployeeRolesTests
{
    private readonly Mock<IUserTenantRoleRepository> _assignments = new();
    private readonly EmployeeService _service;

    public EmployeeRolesTests()
    {
        var localizer = new Mock<IStringLocalizer<Messages>>();
        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedString(key, key));
        localizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string key, object[] _) => new LocalizedString(key, key));
        var roles = new Mock<ITenantRoleRepository>();
        roles.Setup(r => r.GetAssignableRoleNamesAsync()).ReturnsAsync(["Admin"]);
        var employees = new Mock<IEmployeeRepository>();
        employees.Setup(r => r.GetEmployeeByIdAsync(1)).ReturnsAsync(new EmployeeResult { UserId = "ana", TenantId = 5 });
        _assignments.Setup(r => r.GetRoleNamesAsync("ana", 5)).ReturnsAsync(["Held"]);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.InTransactionAsync(It.IsAny<Func<Task<EmployeeResult>>>())).Returns((Func<Task<EmployeeResult>> action) => action());
        _service = new EmployeeService(employees.Object, null!, null!, null!, null!, _assignments.Object, roles.Object, null!, null!, localizer.Object, unitOfWork.Object);
    }

    [Theory]
    [InlineData("Platform", "RoleNotTenantAssignable")]
    [InlineData("superadmin", "SuperAdminNotTenantAssignable")]
    public async Task A_Role_Of_The_Platform_Is_Refused(string role, string message)
    {
        Assert.Equal(message, (await Assert.ThrowsAsync<UserMessageException>(() => _service.AssignRolesAsync(1, [new() { RoleName = role }]))).Message);
        Assert.Equal(message, (await Assert.ThrowsAsync<UserMessageException>(() => _service.InviteEmployeeAsync(new() { RoleName = role }))).Message);
        _assignments.Verify(r => r.AssignRolesAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<IList<RoleAssignmentRequest>>()), Times.Never);
    }

    [Fact]
    public async Task The_Others_And_Those_The_Person_Already_Has_Are_Saved()
    {
        await _service.AssignRolesAsync(1, [new() { RoleName = "Admin" }, new() { RoleName = "Held" }]);
        _assignments.Verify(r => r.AssignRolesAsync("ana", 5, It.Is<IList<RoleAssignmentRequest>>(a => a.Count == 2)), Times.Once);
    }

    [Fact]
    public async Task Only_Roles_Without_Platform_Permissions_Are_Offered()
    {
        var request = new Mock<IHttpContextAccessor>();
        await using var context = new HekutenantcoreappDbContext(new DbContextOptionsBuilder<HekutenantcoreappDbContext>()
            .UseInMemoryDatabase(nameof(Only_Roles_Without_Platform_Permissions_Are_Offered)).Options, request.Object, NullCategoryLogger.Instance);
        var manager = new RoleManager<IdentityRole>(new RoleStore<IdentityRole>(context), [], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!);
        foreach (var (name, module) in new[] { ("SuperAdmin", "Any"), ("Tenant", nameof(EmployeesPermission)), ("Platform", nameof(AppSettingsPermission)) })
        {
            var role = new IdentityRole(name);
            await manager.CreateAsync(role);
            await manager.AddClaimAsync(role, new Claim(module, "Read"));
        }

        Assert.Equal(["Tenant"], await new TenantRoleRepository(manager).GetAssignableRoleNamesAsync());
    }
}
