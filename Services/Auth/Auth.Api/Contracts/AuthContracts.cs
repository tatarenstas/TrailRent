using System.ComponentModel.DataAnnotations;

namespace TrailRent.Auth.Api.Contracts;

public sealed record RegisterRequest(
    [Required, StringLength(50, MinimumLength = 3)] string Username,
    [Required, EmailAddress] string Email,
    [Required] string Password,
    string? FullName);

public sealed record LoginRequest([Required] string UsernameOrEmail, [Required] string Password);

/// <summary>Access token goes in the body; the refresh token is only in the HttpOnly cookie.</summary>
public sealed record TokenResponse(string AccessToken, string TokenType, int ExpiresIn, DateTimeOffset RefreshTokenExpiresAt);

/// <summary>revoke-token: optional explicit token (admin / another device); otherwise the cookie is revoked.</summary>
public sealed record RevokeTokenRequest(string? RefreshToken);

public sealed record VerifyEmailRequest([Required] string UserId, [Required] string Token);

public sealed record EmailRequest([Required, EmailAddress] string Email);

public sealed record ResetPasswordRequest([Required, EmailAddress] string Email, [Required] string Token, [Required] string NewPassword);

public sealed record ChangePasswordRequest([Required] string CurrentPassword, [Required] string NewPassword);

public sealed record UserResponse(string Id, string UserName, string? Email, bool EmailConfirmed, string? FullName, string? PhoneNumber, DateTimeOffset CreatedAt, IList<string> Roles);

public sealed record UpdateUserRequest([StringLength(200)] string? FullName, [Phone] string? PhoneNumber);

public sealed record AssignRoleRequest([Required] string Role);

public sealed record RefreshTokenResponse(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, string? CreatedByIp, DateTimeOffset? RevokedAt, string? RevokedReason, bool IsActive);
