using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using TrailRent.Auth.Api.Contracts;
using TrailRent.Auth.Api.Data;
using TrailRent.Auth.Api.Services;

namespace TrailRent.Auth.Api.Controllers;

[ApiController]
[Route("auth")]
public sealed class AuthController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    IJwtTokenService jwt,
    RefreshTokenService refreshTokens,
    IEmailSender email,
    IOptions<JwtSettings> jwtOptions) : ControllerBase
{
    public const string RefreshCookie = "trailrent_refresh";

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        var user = new ApplicationUser { UserName = request.Username, Email = request.Email, FullName = request.FullName };
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded) return IdentityProblem(created);

        await users.AddToRoleAsync(user, Roles.User); // every new account gets the User role
        await SendVerificationAsync(user, ct);
        return CreatedAtAction(nameof(UsersController.Get), "Users", new { id = user.Id },
            new { user.Id, user.UserName, user.Email, message = "Account created. Confirm the email before logging in." });
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<TokenResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var user = request.UsernameOrEmail.Contains('@')
            ? await users.FindByEmailAsync(request.UsernameOrEmail)
            : await users.FindByNameAsync(request.UsernameOrEmail);
        if (user is null) return Unauthorized(Error("Invalid credentials."));

        // SignIn.RequireConfirmedEmail = true → NotAllowed for unconfirmed accounts; lockout after 5 failures.
        var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (result.IsLockedOut) return StatusCode(StatusCodes.Status423Locked, Error("Account is locked. Try again later."));
        if (result.IsNotAllowed) return StatusCode(StatusCodes.Status403Forbidden, Error("Email is not confirmed."));
        if (!result.Succeeded) return Unauthorized(Error("Invalid credentials."));

        var refresh = await refreshTokens.IssueAsync(user, ClientIp(), ct);
        return await TokenResponseAsync(user, refresh);
    }

    [AllowAnonymous]
    [HttpPost("refresh-token")]
    public async Task<ActionResult<TokenResponse>> RefreshToken(CancellationToken ct)
    {
        var rotation = await refreshTokens.RotateAsync(Request.Cookies[RefreshCookie], ClientIp(), ct);
        if (rotation.Failure != RefreshFailure.None)
        {
            Response.Cookies.Delete(RefreshCookie, CookieOptions(DateTimeOffset.UnixEpoch));
            return Unauthorized(Error($"Refresh token rejected: {rotation.Failure}."));
        }
        return await TokenResponseAsync(rotation.User!, rotation.NewToken!);
    }

    [Authorize]
    [HttpPost("revoke-token")]
    public async Task<IActionResult> RevokeToken(RevokeTokenRequest? request, CancellationToken ct)
    {
        var token = request?.RefreshToken ?? Request.Cookies[RefreshCookie];
        if (string.IsNullOrWhiteSpace(token)) return BadRequest(Error("Refresh token is required."));

        var revoked = await refreshTokens.RevokeAsync(token, CurrentUserId, User.IsInRole(Roles.Admin), "Revoked by user", ct);
        if (!revoked) return NotFound(Error("Active refresh token not found."));
        if (request?.RefreshToken is null) Response.Cookies.Delete(RefreshCookie, CookieOptions(DateTimeOffset.UnixEpoch));
        return NoContent();
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (Request.Cookies[RefreshCookie] is { } token)
            await refreshTokens.RevokeAsync(token, CurrentUserId, isAdmin: false, "Logout", ct);
        Response.Cookies.Delete(RefreshCookie, CookieOptions(DateTimeOffset.UnixEpoch));
        // The access token stays valid until it expires (max 15 min) — that is why its lifetime is short.
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request)
    {
        var user = await users.FindByIdAsync(request.UserId);
        if (user is null) return BadRequest(Error("Invalid verification token."));
        if (user.EmailConfirmed) return BadRequest(Error("Email is already confirmed; the token was single-use."));

        var result = await users.ConfirmEmailAsync(user, Decode(request.Token));
        if (!result.Succeeded) return BadRequest(Error("Invalid or expired verification token."));

        // A new security stamp invalidates every other token generated for this user (single use).
        await users.UpdateSecurityStampAsync(user);
        return Ok(new { message = "Email confirmed. You can log in now." });
    }

    [AllowAnonymous]
    [HttpPost("resend-verification")]
    public async Task<IActionResult> ResendVerification(EmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is { EmailConfirmed: false })
        {
            await users.UpdateSecurityStampAsync(user); // the previous verification link stops working
            await SendVerificationAsync(user, ct);
        }
        // Same answer for unknown addresses: no account enumeration.
        return Accepted(new { message = "If the account exists and is not confirmed, a new letter was sent." });
    }

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(EmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is { EmailConfirmed: true })
        {
            var token = Encode(await users.GeneratePasswordResetTokenAsync(user));
            var link = $"{Request.Scheme}://{Request.Host}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={token}";
            await email.SendAsync(user.Email!, "TrailRent: reset your password", $"Reset link (valid 2 hours, single use): {link}", token, ct);
        }
        return Accepted(new { message = "If the account exists, a reset letter was sent." });
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null) return BadRequest(Error("Invalid or expired reset token."));

        // ResetPasswordAsync rotates the security stamp, so the same token cannot be used twice.
        var result = await users.ResetPasswordAsync(user, Decode(request.Token), request.NewPassword);
        if (!result.Succeeded) return IdentityProblem(result);

        var revoked = await refreshTokens.RevokeAllAsync(user.Id, "Password reset", ct);
        return Ok(new { message = "Password changed. All sessions were signed out.", revokedRefreshTokens = revoked });
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(CurrentUserId);
        if (user is null) return Unauthorized();

        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded) return IdentityProblem(result);

        await refreshTokens.RevokeAllAsync(user.Id, "Password changed", ct);
        var refresh = await refreshTokens.IssueAsync(user, ClientIp(), ct); // keep the current device signed in
        SetRefreshCookie(refresh);
        return NoContent();
    }

    private async Task SendVerificationAsync(ApplicationUser user, CancellationToken ct)
    {
        var token = Encode(await users.GenerateEmailConfirmationTokenAsync(user));
        var link = $"{Request.Scheme}://{Request.Host}/verify-email?userId={user.Id}&token={token}";
        await email.SendAsync(user.Email!, "TrailRent: confirm your email", $"Confirm link (valid 2 hours, single use): {link}", token, ct);
    }

    private async Task<ActionResult<TokenResponse>> TokenResponseAsync(ApplicationUser user, GeneratedRefreshToken refresh)
    {
        var roles = await users.GetRolesAsync(user);
        SetRefreshCookie(refresh);
        var settings = jwtOptions.Value;
        return Ok(new TokenResponse(jwt.GenerateAccessToken(user, roles), "Bearer", settings.AccessTokenMinutes * 60, refresh.Entity.ExpiresAt));
    }

    private void SetRefreshCookie(GeneratedRefreshToken refresh) =>
        Response.Cookies.Append(RefreshCookie, refresh.Value, CookieOptions(refresh.Entity.ExpiresAt));

    // HttpOnly: JavaScript (and therefore XSS) cannot read the refresh token. Path=/auth: sent only to the Auth Service.
    private CookieOptions CookieOptions(DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/auth",
        Expires = expires,
        IsEssential = true,
    };

    private string CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? "";

    private string? ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();

    private static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string Decode(string token)
    {
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { return ""; }
    }

    private static ProblemDetails Error(string detail) => new() { Detail = detail };

    private ActionResult IdentityProblem(IdentityResult result)
    {
        foreach (var error in result.Errors) ModelState.AddModelError(error.Code, error.Description);
        return ValidationProblem(ModelState);
    }
}
