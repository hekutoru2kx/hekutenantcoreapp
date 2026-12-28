using Hekutenantcoreapp.Domain.Enums.Permissions;

namespace Hekutenantcoreapp.Domain.Catalogs;

// Permission modules that belong to a part of the app that can be switched off. When the setting
// is not "true", TokenService leaves these permissions out of every token, so the API refuses the
// requests and the menus stay hidden. A change applies from the next sign-in.
public static class OptionalModuleCatalog
{
    public static readonly (string PermissionModule, string SettingKey)[] Modules =
    [
        (nameof(LedgerPermission), "Modules:Household"),
    ];

    public static bool IsEnabled(string permissionModule, Func<string, string?> readSetting)
    {
        foreach (var (module, settingKey) in Modules)
            if (module == permissionModule)
                return bool.TryParse(readSetting(settingKey), out var enabled) && enabled;

        return true;
    }
}
