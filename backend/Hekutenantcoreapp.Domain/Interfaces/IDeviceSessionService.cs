using Hekutenantcoreapp.Domain.Models;

namespace Hekutenantcoreapp.Domain.Interfaces;

public interface IDeviceSessionService
{
    // Call only after checking who the user is.
    Task<AuthResult> StartAsync(string userId, int? tenantId, string deviceName);
    Task<AuthResult> RefreshAsync(string refreshToken);
    Task SetTenantAsync(string userId, Guid sessionId, int tenantId);
    Task<IReadOnlyList<DeviceSessionResult>> GetActiveAsync(string userId);
    Task RevokeAsync(string userId, Guid sessionId);
}
