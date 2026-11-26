using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TrailRent.Auth.Api.Data;

namespace TrailRent.Auth.Api.Services;

public sealed class JwtSettings
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "trailrent-auth";
    public string Audience { get; set; } = "trailrent-api";
    public string SecretKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;

    public SymmetricSecurityKey SigningKey() => new(Encoding.UTF8.GetBytes(SecretKey));
}

/// <summary>A freshly generated refresh token: the raw value goes to the cookie, the entity (hash only) to the DB.</summary>
public sealed record GeneratedRefreshToken(string Value, RefreshToken Entity);

public interface IJwtTokenService
{
    string GenerateAccessToken(ApplicationUser user, IEnumerable<string> roles);
    GeneratedRefreshToken GenerateRefreshToken(string userId, string? ipAddress);
    ClaimsPrincipal? ValidateToken(string accessToken);
    string HashRefreshToken(string value);
}

public sealed class JwtTokenService(IOptions<JwtSettings> options, TimeProvider clock) : IJwtTokenService
{
    private readonly JwtSettings _settings = options.Value;

    public string GenerateAccessToken(ApplicationUser user, IEnumerable<string> roles)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.UniqueName, user.UserName!),
            new(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        // ClaimTypes.Role is written as the short "role" claim by JwtSecurityTokenHandler.
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));

        var now = clock.GetUtcNow().UtcDateTime;
        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now,
            expires: now.AddMinutes(_settings.AccessTokenMinutes), // 15 minutes
            signingCredentials: new SigningCredentials(_settings.SigningKey(), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public GeneratedRefreshToken GenerateRefreshToken(string userId, string? ipAddress)
    {
        var value = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        var now = clock.GetUtcNow();
        return new GeneratedRefreshToken(value, new RefreshToken
        {
            UserId = userId,
            TokenHash = HashRefreshToken(value),
            CreatedAt = now,
            ExpiresAt = now.AddDays(_settings.RefreshTokenDays), // 7 days
            CreatedByIp = ipAddress,
        });
    }

    public ClaimsPrincipal? ValidateToken(string accessToken)
    {
        try
        {
            return new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(accessToken, TokenValidation(_settings), out _);
        }
        catch (SecurityTokenException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public string HashRefreshToken(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static TokenValidationParameters TokenValidation(JwtSettings settings) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = settings.Issuer,
        ValidateAudience = true,
        ValidAudience = settings.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = settings.SigningKey(),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = JwtRegisteredClaimNames.UniqueName,
        RoleClaimType = "role",
    };
}
