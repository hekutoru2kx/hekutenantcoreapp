using Hekutenantcoreapp.Application.DTOs;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Domain.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Hekutenantcoreapp.Domain.Models;
using System.Security.Claims;

namespace Hekutenantcoreapp.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IMultiTenantSettingsService _multiTenantSettingsService;
    private readonly IConfiguration _configuration;
    private readonly ICategoryLogger _categoryLogger;

    public AuthController(IAuthService authService, IMultiTenantSettingsService multiTenantSettingsService, IConfiguration configuration, ICategoryLogger categoryLogger)
    {
        _authService = authService;
        _multiTenantSettingsService = multiTenantSettingsService;
        _configuration = configuration;
        _categoryLogger = categoryLogger;
    }

    // [AllowAnonymous] pre-auth lookup for the Register page: whether it should show a tenant
    // dropdown at all, and what to fall back to when it doesn't.
    [HttpGet("registration-tenant-info")]
    [AllowAnonymous]
    public async Task<IActionResult> RegistrationTenantInfo()
    {
        var settings = await _multiTenantSettingsService.GetSettingsAsync();
        return Ok(new RegistrationTenantInfoDto
        {
            TenantSelectionEnabled = !(settings.DefaultTenantLoginEnabled || settings.MultiTenantDisabled),
            DefaultTenantId = settings.DefaultTenantId,
            DefaultTenantName = settings.DefaultTenantName
        });
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterDto dto)
    {
        try
        {
            var result = await _authService.RegisterAsync(new RegisterRequest
            {
                UserName = dto.UserName,
                Email = dto.Email,
                Password = dto.Password,
                TenantId = dto.TenantId
            }, GetFrontendBaseUrl());
            return Ok(MapToDto(result));
        }
        catch (Exception ex)
        {
            _categoryLogger.LogError(LogCategory.Http, $"Unhandled exception in {nameof(AuthController)}", ex);
            return BadRequest(this.UserMessage(ex));
        }
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        try
        {
            var result = await _authService.LoginAsync(dto.Email, dto.Password);
            return Ok(MapToDto(result));
        }
        catch (Exception ex)
        {
            _categoryLogger.LogError(LogCategory.Http, $"Unhandled exception in {nameof(AuthController)}", ex);
            return BadRequest(this.UserMessage(ex));
        }
    }

    [HttpPost("google")]
    public async Task<IActionResult> GoogleAuth(GoogleAuthDto dto)
    {
        try
        {
            var result = await _authService.LoginOrRegisterWithGoogleAsync(dto.IdToken, dto.TenantId);
            return Ok(MapToDto(result));
        }
        catch (Exception ex)
        {
            _categoryLogger.LogError(LogCategory.Http, $"Unhandled exception in {nameof(AuthController)}", ex);
            return BadRequest(this.UserMessage(ex));
        }
    }

    [HttpPost("select-tenant")]
    [Authorize]
    public async Task<IActionResult> SelectTenant(SelectTenantDto dto)
    {
        try
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var result = await _authService.SelectTenantAsync(userId, dto.TenantId);
            return Ok(MapToDto(result));
        }
        catch (Exception ex)
        {
            _categoryLogger.LogError(LogCategory.Http, $"Unhandled exception in {nameof(AuthController)}", ex);
            return BadRequest(this.UserMessage(ex));
        }
    }

    [HttpPost("join-tenant")]
    [Authorize]
    public async Task<IActionResult> JoinTenant(SelectTenantDto dto)
    {
        try
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var result = await _authService.JoinTenantAsPatientAsync(userId, dto.TenantId);
            return Ok(MapToDto(result));
        }
        catch (Exception ex)
        {
            _categoryLogger.LogError(LogCategory.Http, $"Unhandled exception in {nameof(AuthController)}", ex);
            return BadRequest(this.UserMessage(ex));
        }
    }

    [HttpGet("available-tenants")]
    [Authorize]
    public async Task<IActionResult> AvailableTenants()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var tenants = await _authService.GetAvailableTenantsAsync(userId);
        return Ok(tenants.Select(t => new TenantSummaryDto { Id = t.Id, Name = t.Name }));
    }

    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailDto dto)
    {
        try
        {
            await _authService.ConfirmEmailAsync(dto.UserId, dto.Token);
            return Ok();
        }
        catch (Exception ex)
        {
            _categoryLogger.LogError(LogCategory.Http, $"Unhandled exception in {nameof(AuthController)}", ex);
            return BadRequest(this.UserMessage(ex));
        }
    }

    [HttpPost("resend-confirmation")]
    public async Task<IActionResult> ResendConfirmation(ResendConfirmationDto dto)
    {
        // Always 200 — never reveal whether the address is registered or already confirmed.
        await _authService.ResendConfirmationAsync(dto.Email, GetFrontendBaseUrl());
        return Ok();
    }

    [HttpPost("assign-role")]
    [Authorize(Roles = "SuperAdmin")]
    public async Task<IActionResult> AssignRole([FromBody] AssignRoleDto dto)
    {
        try
        {
            await _authService.AssignRoleAsync(dto.Email, dto.Role);
            return Ok(new { message = $"{dto.Email} assigned to {dto.Role}" });
        }
        catch (Exception ex)
        {
            _categoryLogger.LogError(LogCategory.Http, $"Unhandled exception in {nameof(AuthController)}", ex);
            return BadRequest(this.UserMessage(ex));
        }
    }

    private static AuthResponseDto MapToDto(AuthResult result) => new()
    {
        Token = result.Token,
        Email = result.Email,
        UserName = result.UserName,
        MustChangePassword = result.MustChangePassword,
        PreferredTheme = result.PreferredTheme,
        PreferredLanguage = result.PreferredLanguage,
        TenantId = result.TenantId,
        TenantName = result.TenantName,
        AvailableTenants = result.AvailableTenants.Select(t => new TenantSummaryDto { Id = t.Id, Name = t.Name }).ToList(),
        MultiTenantDisabled = result.MultiTenantDisabled,
        RequiresEmailConfirmation = result.RequiresEmailConfirmation
    };

    // Where email confirmation links point. Configured App:FrontendBaseUrl wins; otherwise
    // fall back to this request's own origin, which is correct in production where the SPA is
    // served from the same host as the API.
    private string GetFrontendBaseUrl()
    {
        var configured = _configuration["App:FrontendBaseUrl"];
        return !string.IsNullOrWhiteSpace(configured)
            ? configured
            : $"{Request.Scheme}://{Request.Host}";
    }
}
