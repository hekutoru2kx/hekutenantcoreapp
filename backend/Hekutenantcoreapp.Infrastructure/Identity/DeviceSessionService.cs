using System.Security.Cryptography;
using System.Text;
using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Application.Resources;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Domain.Interfaces;
using Hekutenantcoreapp.Domain.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Hekutenantcoreapp.Infrastructure.Identity;

// Phones that stay signed in. The token ("session id.secret") changes on every use:
// - The previous one is still accepted, because the answer with the new one can get lost on the way.
// - Any older or unknown secret means that someone else used the token, so the session ends.
// A phone must therefore make one refresh at a time and save the new token before going on.
public class DeviceSessionService(
    HekutenantcoreappDbContext context, IAuthService auth, IStringLocalizer<Messages> localizer, ICategoryLogger logger) : IDeviceSessionService
{
    // Counted from the last use.
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    private const int MaxNameLength = 100;

    public async Task<AuthResult> StartAsync(string userId, int? tenantId, string deviceName)
    {
        var now = DateTime.UtcNow;
        var name = deviceName.Trim();
        var session = new DeviceSession
        {
            Id = Guid.CreateVersion7(), UserId = userId, TenantId = tenantId, CreatedAt = now,
            DeviceName = name.Length <= MaxNameLength ? name : name[..MaxNameLength]
        };
        var token = Renew(session, now);
        context.Add(session);
        await context.SaveChangesAsync();

        logger.Log(LogCategory.Security, LogLevel.Information, $"Device session {session.Id} started for user {userId}");
        return await IssueAsync(session, token);
    }

    public async Task<AuthResult> RefreshAsync(string refreshToken)
    {
        var parts = (refreshToken ?? "").Split('.');
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out var id)) throw Ended();
        var hash = Hash(parts[1]);

        for (var firstTry = true; ; firstTry = false)
        {
            var now = DateTime.UtcNow;
            var session = await context.DeviceSessions.FirstOrDefaultAsync(s => s.Id == id);
            if (session == null || session.RevokedAt != null || session.ExpiresAt <= now) throw Ended();

            var isCurrent = Matches(session.TokenHash, hash);
            if (!isCurrent && !Matches(session.PreviousTokenHash, hash))
            {
                session.RevokedAt = now;
                await context.SaveChangesAsync();
                logger.Log(LogCategory.Security, LogLevel.Warning,
                    $"Device session {id} of user {session.UserId} ended: an old token was used, so it may have been copied");
                throw Ended();
            }
            if (!await context.Users.AnyAsync(u => u.Id == session.UserId && u.IsActive)) throw Ended();

            if (isCurrent) session.PreviousTokenHash = session.TokenHash;
            var token = Renew(session, now);
            try
            {
                await context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException) when (firstTry)
            {
                // Two refreshes at the same moment: this token is now the previous one.
                context.ChangeTracker.Clear();
                continue;
            }
            return await IssueAsync(session, token);
        }
    }

    // Call only after checking that the user may enter the tenant.
    public async Task SetTenantAsync(string userId, Guid sessionId, int tenantId)
    {
        var session = await context.DeviceSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId) ?? throw Ended();
        session.TenantId = tenantId;
        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<DeviceSessionResult>> GetActiveAsync(string userId)
    {
        var now = DateTime.UtcNow;
        return await context.DeviceSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastUsedAt)
            .Select(s => new DeviceSessionResult(s.Id, s.DeviceName, s.CreatedAt, s.LastUsedAt)).ToListAsync();
    }

    public async Task RevokeAsync(string userId, Guid sessionId)
    {
        await context.RevokeDeviceSessionsAsync(userId, sessionId);
        logger.Log(LogCategory.Security, LogLevel.Information, $"Device session {sessionId} ended by user {userId}");
    }

    private async Task<AuthResult> IssueAsync(DeviceSession session, string token)
    {
        var result = await auth.IssueForDeviceAsync(session.UserId, session.TenantId, session.Id);
        result.RefreshToken = token;
        return result;
    }

    private static string Renew(DeviceSession session, DateTime now)
    {
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        session.TokenHash = Hash(secret);
        session.LastUsedAt = now;
        session.ExpiresAt = now + Lifetime;
        return $"{session.Id:N}.{secret}";
    }

    // The secret is random and long, so a plain hash is enough: there is nothing to guess.
    private static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static bool Matches(string? stored, string hash) =>
        stored != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(hash));

    private DeviceSessionEndedException Ended() => new(localizer["DeviceSessionEnded"]);
}

public static class DeviceSessionExtensions
{
    // Without a session id: all of them, for when the password changes.
    public static async Task RevokeDeviceSessionsAsync(this HekutenantcoreappDbContext context, string userId, Guid? sessionId = null)
    {
        var sessions = await context.DeviceSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null && (sessionId == null || s.Id == sessionId)).ToListAsync();
        foreach (var session in sessions) session.RevokedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
    }
}
