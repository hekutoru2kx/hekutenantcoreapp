namespace Hekutenantcoreapp.Application.DTOs;

public class AuthResponseDto
{
    public string UserName { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    // Only when a phone signs in with a device name, or refreshes its session.
    public string? RefreshToken { get; set; }
    public string Email { get; set; } = string.Empty;
    
    public bool MustChangePassword { get; set; }

    public string PreferredTheme { get; set; } = "azure";

    public string PreferredLanguage { get; set; } = string.Empty;

    public int? TenantId { get; set; }
    public string? TenantName { get; set; }
    public IList<TenantSummaryDto> AvailableTenants { get; set; } = new List<TenantSummaryDto>();
    public bool MultiTenantDisabled { get; set; }

    // True when registration succeeded but the user must confirm their email before logging
    // in. Token is empty in that case.
    public bool RequiresEmailConfirmation { get; set; }
}