using Microsoft.EntityFrameworkCore;
using TrailRent.Auth.Api.Data;

namespace TrailRent.Auth.Api.Services;

public enum RefreshFailure { None, Missing, Unknown, Inactive, ReuseDetected }

public sealed record RotationResult(ApplicationUser? User, GeneratedRefreshToken? NewToken, RefreshFailure Failure);

/// <summary>Issue, rotate and revoke refresh tokens stored in the RefreshTokens table.</summary>
public sealed class RefreshTokenService(ApplicationDbContext db, IJwtTokenService jwt, TimeProvider clock)
{
    public async Task<GeneratedRefreshToken> IssueAsync(ApplicationUser user, string? ip, CancellationToken ct)
    {
        var generated = jwt.GenerateRefreshToken(user.Id, ip);
        db.RefreshTokens.Add(generated.Entity);
        await db.SaveChangesAsync(ct);
        return generated;
    }

    /// <summary>
    /// Rotation: the presented token is revoked and replaced by a new one in the same transaction.
    /// Presenting an already revoked token means it was stolen or replayed, so every active token of the user is revoked.
    /// </summary>
    public async Task<RotationResult> RotateAsync(string? rawToken, string? ip, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return new(null, null, RefreshFailure.Missing);

        var now = clock.GetUtcNow();
        var hash = jwt.HashRefreshToken(rawToken);
        var current = await db.RefreshTokens.Include(t => t.User).SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (current?.User is null) return new(null, null, RefreshFailure.Unknown);

        if (current.RevokedAt is not null && current.ReplacedByTokenHash is not null)
        {
            await RevokeAllAsync(current.UserId, "Reuse of a rotated token detected", ct);
            return new(null, null, RefreshFailure.ReuseDetected);
        }
        if (!current.IsActive(now)) return new(null, null, RefreshFailure.Inactive);

        // One SaveChangesAsync = one database transaction: the old token is revoked and the new one stored atomically.
        var replacement = jwt.GenerateRefreshToken(current.UserId, ip);
        current.RevokedAt = now;
        current.RevokedReason = "Rotated";
        current.ReplacedByTokenHash = replacement.Entity.TokenHash;
        db.RefreshTokens.Add(replacement.Entity);
        await db.SaveChangesAsync(ct);

        return new(current.User, replacement, RefreshFailure.None);
    }

    /// <summary>Revokes one token. Returns false when the token is unknown, already inactive or belongs to another user.</summary>
    public async Task<bool> RevokeAsync(string rawToken, string userId, bool isAdmin, string reason, CancellationToken ct)
    {
        var hash = jwt.HashRefreshToken(rawToken);
        var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null || !token.IsActive(clock.GetUtcNow())) return false;
        if (token.UserId != userId && !isAdmin) return false;

        token.RevokedAt = clock.GetUtcNow();
        token.RevokedReason = reason;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> RevokeAllAsync(string userId, string reason, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var active = await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now)
            .ToListAsync(ct);
        foreach (var token in active)
        {
            token.RevokedAt = now;
            token.RevokedReason = reason;
        }
        await db.SaveChangesAsync(ct);
        return active.Count;
    }
}
