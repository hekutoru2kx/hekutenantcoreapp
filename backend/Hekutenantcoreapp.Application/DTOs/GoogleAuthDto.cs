namespace Hekutenantcoreapp.Application.DTOs;

public class GoogleAuthDto
{
    public string IdToken { get; set; } = string.Empty;
    public int? TenantId { get; set; }
    // Sent by the mobile app only: the phone then stays signed in, see DeviceSession.
    public string? DeviceName { get; set; }
}
