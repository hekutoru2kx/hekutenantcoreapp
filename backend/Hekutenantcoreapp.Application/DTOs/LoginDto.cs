namespace Hekutenantcoreapp.Application.DTOs;

public class LoginDto
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    // Sent by the mobile app only: the phone then stays signed in, see DeviceSession.
    public string? DeviceName { get; set; }
}