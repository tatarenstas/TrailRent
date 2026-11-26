using Duende.IdentityServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TrailRent.IdentityServer.Models;

namespace TrailRent.IdentityServer.Controllers;

[SecurityHeaders]
[AllowAnonymous]
public sealed class HomeController(IIdentityServerInteractionService interaction, IWebHostEnvironment environment) : Controller
{
    public IActionResult Index() => View();

    /// <summary>Shows OAuth protocol errors (e.g. a public client that sent no PKCE code_challenge).</summary>
    public async Task<IActionResult> Error(string? errorId)
    {
        var message = await interaction.GetErrorContextAsync(errorId);
        if (message is not null && !environment.IsDevelopment()) message.ErrorDescription = null;
        return View("Error", new ErrorViewModel { Error = message });
    }
}
