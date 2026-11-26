using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrailRent.Auth.Api.Contracts;
using TrailRent.Auth.Api.Data;
using TrailRent.Auth.Api.Services;

namespace TrailRent.Auth.Api.Controllers;

[ApiController]
[Route("users")]
[Authorize]
public sealed class UsersController(
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles,
    ApplicationDbContext db,
    RefreshTokenService refreshTokens,
    TimeProvider clock) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<IEnumerable<UserResponse>>> List(CancellationToken ct)
    {
        var all = await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync(ct);
        var result = new List<UserResponse>(all.Count);
        foreach (var user in all) result.Add(await ToResponseAsync(user));
        return result;
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<UserResponse>> Get(string id)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var user = await users.FindByIdAsync(id);
        return user is null ? NotFound() : await ToResponseAsync(user);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<UserResponse>> Update(string id, UpdateUserRequest request)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();

        user.FullName = request.FullName;
        user.PhoneNumber = request.PhoneNumber;
        var result = await users.UpdateAsync(user);
        return result.Succeeded ? await ToResponseAsync(user) : ValidationProblem(Describe(result));
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(string id)
    {
        if (id == CurrentUserId) return BadRequest(new ProblemDetails { Detail = "An admin cannot delete their own account." });
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        var result = await users.DeleteAsync(user); // refresh tokens are removed by cascade
        return result.Succeeded ? NoContent() : ValidationProblem(Describe(result));
    }

    [HttpGet("{id}/refresh-tokens")]
    public async Task<ActionResult<IEnumerable<RefreshTokenResponse>>> RefreshTokens(string id, CancellationToken ct)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var now = clock.GetUtcNow();
        var history = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.UserId == id)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(ct);
        // Hashes are never returned: the history shows metadata only.
        return history.Select(t => new RefreshTokenResponse(t.Id, t.CreatedAt, t.ExpiresAt, t.CreatedByIp, t.RevokedAt, t.RevokedReason, t.IsActive(now))).ToList();
    }

    [HttpGet("{id}/roles")]
    public async Task<ActionResult<IList<string>>> GetRoles(string id)
    {
        var user = await users.FindByIdAsync(id);
        return user is null ? NotFound() : Ok(await users.GetRolesAsync(user));
    }

    [HttpPost("{id}/roles")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AssignRole(string id, AssignRoleRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (!await roles.RoleExistsAsync(request.Role)) return BadRequest(new ProblemDetails { Detail = $"Unknown role '{request.Role}'." });
        if (await users.IsInRoleAsync(user, request.Role)) return Conflict(new ProblemDetails { Detail = "User already has the role." });

        var result = await users.AddToRoleAsync(user, request.Role);
        if (!result.Succeeded) return ValidationProblem(Describe(result));
        // Roles live in the JWT: force a fresh login on every device so the new role appears in the next token.
        await refreshTokens.RevokeAllAsync(user.Id, "Roles changed", ct);
        return NoContent();
    }

    [HttpDelete("{id}/roles/{role}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RemoveRole(string id, string role, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (!await users.IsInRoleAsync(user, role)) return NotFound();
        if (role == Roles.Admin && id == CurrentUserId) return BadRequest(new ProblemDetails { Detail = "An admin cannot remove their own Admin role." });

        var result = await users.RemoveFromRoleAsync(user, role);
        if (!result.Succeeded) return ValidationProblem(Describe(result));
        await refreshTokens.RevokeAllAsync(user.Id, "Roles changed", ct);
        return NoContent();
    }

    /// <summary>Owner-or-admin check: userId from the token (sub) must match {id}, otherwise the caller must be Admin.</summary>
    private bool IsOwnerOrAdmin(string id) => id == CurrentUserId || User.IsInRole(Roles.Admin);

    private string CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? "";

    private async Task<UserResponse> ToResponseAsync(ApplicationUser user) =>
        new(user.Id, user.UserName!, user.Email, user.EmailConfirmed, user.FullName, user.PhoneNumber, user.CreatedAt, await users.GetRolesAsync(user));

    private ValidationProblemDetails Describe(IdentityResult result)
    {
        foreach (var error in result.Errors) ModelState.AddModelError(error.Code, error.Description);
        return new ValidationProblemDetails(ModelState);
    }
}
