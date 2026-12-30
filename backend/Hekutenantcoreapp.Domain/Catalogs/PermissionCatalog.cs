using Hekutenantcoreapp.Domain.Enums.Permissions;

namespace Hekutenantcoreapp.Domain.Catalogs;

public static class PermissionCatalog
{
    public static readonly (string Module, Type EnumType)[] Modules =
    [
        (nameof(RolesPermission), typeof(RolesPermission)),
        (nameof(UserManagementPermission), typeof(UserManagementPermission)),
        (nameof(PersonsPermission), typeof(PersonsPermission)),
        (nameof(TenantsPermission), typeof(TenantsPermission)),
        (nameof(EmployeesPermission), typeof(EmployeesPermission)),
        (nameof(MultiTenantSettingsPermission), typeof(MultiTenantSettingsPermission)),
        (nameof(AppSettingsPermission), typeof(AppSettingsPermission)),
        (nameof(LoggingSettingsPermission), typeof(LoggingSettingsPermission)),
    ];

    // About the whole platform, so only for SuperAdmin: never for the Admin of a tenant.
    public static readonly IReadOnlySet<string> GlobalOnly = new HashSet<string>
    {
        nameof(TenantsPermission), nameof(RolesPermission), nameof(UserManagementPermission),
        nameof(MultiTenantSettingsPermission), nameof(LoggingSettingsPermission), nameof(AppSettingsPermission),
    };
}
