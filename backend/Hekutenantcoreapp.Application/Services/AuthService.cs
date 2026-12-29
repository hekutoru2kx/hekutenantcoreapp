using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Domain.Interfaces;
using Hekutenantcoreapp.Domain.Models;
using Microsoft.Extensions.Localization;
using Hekutenantcoreapp.Application.Resources;

namespace Hekutenantcoreapp.Application.Services;

public class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly ITokenService _tokenService;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly IEmailService _emailService;
    private readonly IGoogleTokenValidator _googleTokenValidator;
    private readonly ITenantRepository _tenantRepository;
    private readonly ITenantMembershipRepository _tenantMembershipRepository;
    private readonly IUserTenantRoleRepository _userTenantRoleRepository;
    private readonly IMultiTenantSettingsRepository _multiTenantSettingsRepository;
    private readonly IAppSettingsRepository _appSettingsRepository;

    private readonly EmailTemplates _emailTemplates;
    private readonly IUnitOfWork _unitOfWork;

    public AuthService(
        IUserRepository userRepository,
        ITokenService tokenService,
        IStringLocalizer<Messages> localizer,
        IEmailService emailService,
        EmailTemplates emailTemplates,
        IGoogleTokenValidator googleTokenValidator,
        ITenantRepository tenantRepository,
        ITenantMembershipRepository tenantMembershipRepository,
        IUserTenantRoleRepository userTenantRoleRepository,
        IMultiTenantSettingsRepository multiTenantSettingsRepository,
        IAppSettingsRepository appSettingsRepository,
        IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
        _userRepository = userRepository;
        _tokenService = tokenService;
        _localizer = localizer;
        _emailService = emailService;
        _googleTokenValidator = googleTokenValidator;
        _tenantRepository = tenantRepository;
        _tenantMembershipRepository = tenantMembershipRepository;
        _userTenantRoleRepository = userTenantRoleRepository;
        _multiTenantSettingsRepository = multiTenantSettingsRepository;
        _appSettingsRepository = appSettingsRepository;
        _emailTemplates = emailTemplates;
    }

    // One transaction, so an account is never left behind without its confirmation email.
    public Task<AuthResult> RegisterAsync(RegisterRequest request, string confirmationBaseUrl) =>
        _unitOfWork.InTransactionAsync(() => RegisterCoreAsync(request, confirmationBaseUrl));

    private async Task<AuthResult> RegisterCoreAsync(RegisterRequest request, string confirmationBaseUrl)
    {
        // When the effective flag is on, the tenant dropdown is hidden client-side and the
        // system default tenant is used regardless of whatever the request carries.
        var settings = await _multiTenantSettingsRepository.GetSettingsAsync();
        var tenantId = (settings.DefaultTenantLoginEnabled || settings.MultiTenantDisabled) && settings.DefaultTenantId.HasValue
            ? settings.DefaultTenantId.Value
            : request.TenantId;

        if (!await _tenantRepository.IsActiveTenantAsync(tenantId))
            throw new UserMessageException(_localizer["TenantNotActive"]);

        var appSettings = await _appSettingsRepository.GetSettingsAsync();
        var requireConfirmation = appSettings.RequireEmailConfirmation;

        var userId = await _userRepository.CreateUserAsync(new CreateUserRequest
        {
            UserName = request.UserName,
            Email = request.Email,
            Password = request.Password,
            EmailConfirmed = !requireConfirmation
        });

        // The tenant membership is still created — confirming the address doesn't change which
        // tenant the user asked to join; only the token is withheld until they confirm.
        await _tenantMembershipRepository.CreateAsync(userId, tenantId, TenantMembershipStatus.Active);

        if (requireConfirmation)
        {
            var confirmToken = await _userRepository.GenerateEmailConfirmationTokenAsync(userId);
            var confirmationUrl = BuildConfirmationUrl(confirmationBaseUrl, userId, confirmToken);
            var (confirmSubject, confirmBody) = _emailTemplates.ConfirmEmail(request.UserName, confirmationUrl);
            await _emailService.SendAsync(request.Email, confirmSubject, confirmBody);

            return new AuthResult
            {
                UserId = userId,
                Email = request.Email,
                UserName = request.UserName,
                RequiresEmailConfirmation = true
            };
        }

        var (_, roles, mustChangePassword, preferredTheme, preferredLanguage, _) = await _userRepository.GetUserInfoAsync(userId);
        var tenant = await _tenantRepository.GetTenantByIdAsync(tenantId);
        var result = await MintTenantScopedTokenAsync(
            userId, request.Email, request.UserName, roles.Contains("SuperAdmin"),
            mustChangePassword, preferredTheme, preferredLanguage, tenantId, tenant?.Name);

        var (subject, body) = _emailTemplates.Welcome(request.UserName);
        await _emailService.SendAsync(request.Email, subject, body);

        return result;
    }

    public async Task<AuthResult> LoginAsync(string email, string password)
    {
        var userId = await _userRepository.ValidateUserAsync(email, password)
            ?? throw new UserMessageException(_localizer["InvalidCredentials"]);

        var appSettings = await _appSettingsRepository.GetSettingsAsync();
        if (appSettings.RequireEmailConfirmation && !await _userRepository.IsEmailConfirmedAsync(userId))
            throw new UserMessageException(_localizer["EmailNotConfirmed"]);

        var (userName, roles, mustChangePassword, preferredTheme, preferredLanguage, defaultTenantId) = await _userRepository.GetUserInfoAsync(userId);
        return await ResolveAndMintAsync(userId, email, userName, roles.Contains("SuperAdmin"), mustChangePassword, preferredTheme, preferredLanguage, defaultTenantId);
    }

    public async Task ConfirmEmailAsync(string userId, string token)
    {
        var confirmed = await _userRepository.ConfirmEmailAsync(userId, token);
        if (!confirmed)
            throw new UserMessageException(_localizer["EmailConfirmationInvalid"]);
    }

    // Silent no-op when confirmation isn't required, the address isn't registered, or it's
    // already confirmed — the caller always returns 200 so this never reveals which.
    public async Task ResendConfirmationAsync(string email, string confirmationBaseUrl)
    {
        var appSettings = await _appSettingsRepository.GetSettingsAsync();
        if (!appSettings.RequireEmailConfirmation) return;

        var userId = await _userRepository.FindUserIdByEmailAsync(email);
        if (userId == null) return;
        if (await _userRepository.IsEmailConfirmedAsync(userId)) return;

        var profile = await _userRepository.GetProfileAsync(userId);
        var confirmToken = await _userRepository.GenerateEmailConfirmationTokenAsync(userId);
        var confirmationUrl = BuildConfirmationUrl(confirmationBaseUrl, userId, confirmToken);
        var (subject, body) = _emailTemplates.ConfirmEmail(profile.UserName, confirmationUrl);
        await _emailService.SendAsync(profile.Email, subject, body);
    }

    private static string BuildConfirmationUrl(string baseUrl, string userId, string token) =>
        $"{baseUrl.TrimEnd('/')}/confirm-email?userId={Uri.EscapeDataString(userId)}&token={Uri.EscapeDataString(token)}";

    public async Task AssignRoleAsync(string email, string role)
    {
        await _userRepository.AssignRoleAsync(email, role);
    }

    public async Task<AuthResult> LoginOrRegisterWithGoogleAsync(string idToken, int? tenantId)
    {
        var googleUser = await _googleTokenValidator.ValidateAsync(idToken);

        if (!googleUser.EmailVerified)
            throw new UserMessageException(_localizer["GoogleEmailNotVerified"]);

        var (userId, isNewUser) = await _userRepository.FindOrCreateGoogleUserAsync(googleUser);

        if (isNewUser && tenantId.HasValue)
            await _tenantMembershipRepository.CreateAsync(userId, tenantId.Value, TenantMembershipStatus.Active);

        var (userName, roles, mustChangePassword, preferredTheme, preferredLanguage, defaultTenantId) = await _userRepository.GetUserInfoAsync(userId);
        var isSuperAdmin = roles.Contains("SuperAdmin");

        AuthResult result;
        if (isNewUser && tenantId.HasValue)
        {
            var tenant = await _tenantRepository.GetTenantByIdAsync(tenantId.Value);
            result = await MintTenantScopedTokenAsync(userId, googleUser.Email, userName, isSuperAdmin, mustChangePassword, preferredTheme, preferredLanguage, tenantId, tenant?.Name);
        }
        else
        {
            result = await ResolveAndMintAsync(userId, googleUser.Email, userName, isSuperAdmin, mustChangePassword, preferredTheme, preferredLanguage, defaultTenantId);
        }

        if (isNewUser)
        {
            var (subject, body) = _emailTemplates.Welcome(userName);
            await _emailService.SendAsync(googleUser.Email, subject, body);
        }

        return result;
    }

    public async Task<AuthResult> SelectTenantAsync(string userId, int tenantId, Guid? deviceSessionId = null)
    {
        var (userName, roles, mustChangePassword, preferredTheme, preferredLanguage, _) = await _userRepository.GetUserInfoAsync(userId);
        var isSuperAdmin = roles.Contains("SuperAdmin");

        if (!isSuperAdmin)
        {
            var status = await _tenantMembershipRepository.GetStatusAsync(userId, tenantId);
            if (status == TenantMembershipStatus.Suspended)
                throw new UserMessageException(_localizer["TenantAccessSuspended"]);
            if (status == null)
                throw new UserMessageException(_localizer["NotTenantMember"]);

            await _tenantMembershipRepository.ActivateAsync(userId, tenantId);
        }

        var profile = await _userRepository.GetProfileAsync(userId);
        var tenant = await _tenantRepository.GetTenantByIdAsync(tenantId);
        return await MintTenantScopedTokenAsync(userId, profile.Email, userName, isSuperAdmin, mustChangePassword, preferredTheme, preferredLanguage, tenantId, tenant?.Name, deviceSessionId: deviceSessionId);
    }

    public async Task<AuthResult> JoinTenantAsPatientAsync(string userId, int tenantId, Guid? deviceSessionId = null)
    {
        if (!await _tenantRepository.IsActiveTenantAsync(tenantId))
            throw new UserMessageException(_localizer["TenantNotActive"]);

        var existingStatus = await _tenantMembershipRepository.GetStatusAsync(userId, tenantId);
        if (existingStatus == TenantMembershipStatus.Suspended)
            throw new UserMessageException(_localizer["TenantAccessSuspended"]);
        if (existingStatus != null)
            throw new UserMessageException(_localizer["AlreadyTenantMember"]);

        await _tenantMembershipRepository.CreateAsync(userId, tenantId, TenantMembershipStatus.Active);

        var (userName, roles, mustChangePassword, preferredTheme, preferredLanguage, _) = await _userRepository.GetUserInfoAsync(userId);
        var profile = await _userRepository.GetProfileAsync(userId);
        var tenant = await _tenantRepository.GetTenantByIdAsync(tenantId);
        return await MintTenantScopedTokenAsync(userId, profile.Email, userName, roles.Contains("SuperAdmin"), mustChangePassword, preferredTheme, preferredLanguage, tenantId, tenant?.Name, deviceSessionId: deviceSessionId);
    }

    // Stays in the tenant the phone was working in. When the user can no longer enter it, the answer
    // has no tenant and lists the others, like a sign-in: moving the phone to another one without
    // asking could mix the data it keeps.
    public async Task<AuthResult> IssueForDeviceAsync(string userId, int? tenantId, Guid deviceSessionId)
    {
        var (userName, roles, mustChangePassword, preferredTheme, preferredLanguage, defaultTenantId) = await _userRepository.GetUserInfoAsync(userId);
        var isSuperAdmin = roles.Contains("SuperAdmin");
        var email = (await _userRepository.GetProfileAsync(userId)).Email;
        if (tenantId == null)
            return await ResolveAndMintAsync(userId, email, userName, isSuperAdmin, mustChangePassword, preferredTheme, preferredLanguage, defaultTenantId, deviceSessionId);

        var availableTenants = await GetAvailableTenantsAsync(userId);
        var tenant = availableTenants.FirstOrDefault(t => t.Id == tenantId);
        return await MintTenantScopedTokenAsync(
            userId, email, userName, isSuperAdmin, mustChangePassword, preferredTheme, preferredLanguage,
            tenant?.Id, tenant?.Name, tenant == null ? availableTenants : null, deviceSessionId);
    }

    public async Task<IList<TenantSummaryResult>> GetAvailableTenantsAsync(string userId)
    {
        var (_, roles, _, _, _, _) = await _userRepository.GetUserInfoAsync(userId);
        if (roles.Contains("SuperAdmin"))
            return await _tenantRepository.GetActiveTenantSummariesAsync();

        return await _tenantMembershipRepository.GetMembershipTenantsForUserAsync(userId);
    }

    // Resolves straight to a tenant when there's only one candidate, or when the effective
    // default-login setting (DefaultTenantLoginEnabled, forced on by MultiTenantDisabled) can
    // resolve one via the user's personal default or the system-wide default. Both defaults are
    // only honored if they're still in availableTenants — which already filters to active
    // tenants and non-suspended memberships — so a stale default pointing at a tenant the user
    // lost access to, or that was deactivated, is silently skipped rather than failing. Anything
    // left unresolved falls through to a tenant-less token carrying the candidate list, i.e.
    // today's picker flow — the safety valve that means nobody is ever fully locked out.
    private async Task<AuthResult> ResolveAndMintAsync(
        string userId, string email, string userName, bool isSuperAdmin, bool mustChangePassword, string preferredTheme, string preferredLanguage,
        int? personalDefaultTenantId, Guid? deviceSessionId = null)
    {
        var availableTenants = isSuperAdmin
            ? await _tenantRepository.GetActiveTenantSummariesAsync()
            : await _tenantMembershipRepository.GetMembershipTenantsForUserAsync(userId);

        if (availableTenants.Count == 1)
        {
            return await MintTenantScopedTokenAsync(
                userId, email, userName, isSuperAdmin, mustChangePassword, preferredTheme, preferredLanguage,
                availableTenants[0].Id, availableTenants[0].Name, deviceSessionId: deviceSessionId);
        }

        var settings = await _multiTenantSettingsRepository.GetSettingsAsync();
        if (settings.DefaultTenantLoginEnabled || settings.MultiTenantDisabled)
        {
            var resolved =
                (personalDefaultTenantId.HasValue ? availableTenants.FirstOrDefault(t => t.Id == personalDefaultTenantId.Value) : null)
                ?? (settings.DefaultTenantId.HasValue ? availableTenants.FirstOrDefault(t => t.Id == settings.DefaultTenantId.Value) : null);

            if (resolved != null)
            {
                return await MintTenantScopedTokenAsync(
                    userId, email, userName, isSuperAdmin, mustChangePassword, preferredTheme, preferredLanguage,
                    resolved.Id, resolved.Name, deviceSessionId: deviceSessionId);
            }
        }

        return await MintTenantScopedTokenAsync(
            userId, email, userName, isSuperAdmin, mustChangePassword, preferredTheme, preferredLanguage,
            null, null, availableTenants, deviceSessionId);
    }

    private async Task<AuthResult> MintTenantScopedTokenAsync(
        string userId, string email, string userName, bool isSuperAdmin, bool mustChangePassword, string preferredTheme, string preferredLanguage,
        int? tenantId, string? tenantName = null, IList<TenantSummaryResult>? availableTenants = null,
        Guid? deviceSessionId = null)
    {
        var roleNames = new List<string>();
        if (isSuperAdmin) roleNames.Add("SuperAdmin");
        if (tenantId.HasValue)
            roleNames.AddRange(await _userTenantRoleRepository.GetRoleNamesAsync(userId, tenantId.Value));
        roleNames = roleNames.Distinct().ToList();

        var token = await _tokenService.GenerateTokenAsync(new GenerateTokenRequest
        {
            UserId = userId,
            Email = email,
            UserName = userName,
            Roles = roleNames,
            TenantId = tenantId,
            DeviceSessionId = deviceSessionId
        });

        var settings = await _multiTenantSettingsRepository.GetSettingsAsync();

        return new AuthResult
        {
            Token = token,
            UserId = userId,
            Email = email,
            UserName = userName,
            Roles = roleNames,
            MustChangePassword = mustChangePassword,
            PreferredTheme = preferredTheme,
            PreferredLanguage = preferredLanguage,
            TenantId = tenantId,
            TenantName = tenantName,
            AvailableTenants = availableTenants ?? new List<TenantSummaryResult>(),
            MultiTenantDisabled = settings.MultiTenantDisabled
        };
    }
}
