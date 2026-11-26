using Duende.IdentityServer;
using Duende.IdentityServer.Events;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TrailRent.IdentityServer.Data;
using TrailRent.IdentityServer.Models;

namespace TrailRent.IdentityServer.Controllers;

/// <summary>
/// Quickstart UI (MVC) login and logout pages, adapted from DuendeSoftware/IdentityServer.Quickstart.UI.
/// The Authorization Code Flow redirects here from /connect/authorize with a returnUrl.
/// </summary>
[SecurityHeaders]
[AllowAnonymous]
public sealed class AccountController(
    SignInManager<ApplicationUser> signIn,
    UserManager<ApplicationUser> users,
    IIdentityServerInteractionService interaction,
    IEventService events) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Login(string? returnUrl)
    {
        var context = await interaction.GetAuthorizationContextAsync(returnUrl);
        return View(new LoginViewModel { ReturnUrl = returnUrl, Username = context?.LoginHint, ClientName = context?.Client.ClientName });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string button)
    {
        var context = await interaction.GetAuthorizationContextAsync(model.ReturnUrl);

        if (button != "login")
        {
            if (context is null) return Redirect("~/");
            // Cancel: tell the client the user denied access (OAuth "access_denied").
            await interaction.DenyAuthorizationAsync(context, AuthorizationError.AccessDenied);
            return Redirect(model.ReturnUrl!);
        }

        if (ModelState.IsValid)
        {
            var result = await signIn.PasswordSignInAsync(model.Username!, model.Password!, model.RememberLogin, lockoutOnFailure: true);
            if (result.Succeeded)
            {
                var user = await users.FindByNameAsync(model.Username!);
                await events.RaiseAsync(new UserLoginSuccessEvent(user!.UserName, user.Id, user.UserName, clientId: context?.Client.ClientId));

                if (context is not null || Url.IsLocalUrl(model.ReturnUrl)) return Redirect(model.ReturnUrl!);
                if (string.IsNullOrEmpty(model.ReturnUrl)) return Redirect("~/");
                throw new InvalidOperationException("Invalid return URL.");
            }

            await events.RaiseAsync(new UserLoginFailureEvent(model.Username, "invalid credentials", clientId: context?.Client.ClientId));
            ModelState.AddModelError(string.Empty, result.IsLockedOut ? "Account is locked." : "Invalid username or password.");
        }

        model.ClientName = context?.Client.ClientName;
        model.Password = null;
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Logout(string? logoutId)
    {
        if (User.Identity?.IsAuthenticated != true) return await LoggedOut(logoutId);
        var context = await interaction.GetLogoutContextAsync(logoutId);
        // A logout started by a client (end_session) is confirmed silently; otherwise ask the user.
        return context?.ShowSignoutPrompt == false ? await Logout(new LogoutViewModel { LogoutId = logoutId }) : View(new LogoutViewModel { LogoutId = logoutId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(LogoutViewModel model)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            await signIn.SignOutAsync();
            await events.RaiseAsync(new UserLogoutSuccessEvent(User.FindFirst("sub")?.Value, User.Identity.Name));
        }
        return await LoggedOut(model.LogoutId);
    }

    private async Task<IActionResult> LoggedOut(string? logoutId)
    {
        var context = await interaction.GetLogoutContextAsync(logoutId);
        return View("LoggedOut", new LoggedOutViewModel
        {
            PostLogoutRedirectUri = context?.PostLogoutRedirectUri,
            ClientName = string.IsNullOrEmpty(context?.ClientName) ? context?.ClientId : context.ClientName,
            SignOutIframeUrl = context?.SignOutIFrameUrl,
        });
    }
}
