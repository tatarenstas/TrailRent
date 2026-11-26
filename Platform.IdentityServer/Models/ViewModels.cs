using System.ComponentModel.DataAnnotations;
using Duende.IdentityServer.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace TrailRent.IdentityServer.Models;

public sealed class LoginViewModel
{
    [Required] public string? Username { get; set; }
    [Required] public string? Password { get; set; }
    public bool RememberLogin { get; set; }
    public string? ReturnUrl { get; set; }
    public string? ClientName { get; set; }
}

public sealed class LogoutViewModel
{
    public string? LogoutId { get; set; }
}

public sealed class LoggedOutViewModel
{
    public string? PostLogoutRedirectUri { get; set; }
    public string? ClientName { get; set; }
    public string? SignOutIframeUrl { get; set; }
}

public sealed class ErrorViewModel
{
    public ErrorMessage? Error { get; set; }
}

/// <summary>Security headers from the Quickstart UI: no framing, no sniffing, strict CSP and referrer policy.</summary>
public sealed class SecurityHeadersAttribute : ActionFilterAttribute
{
    public override void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ViewResult) return;
        var headers = context.HttpContext.Response.Headers;
        headers.TryAdd("X-Content-Type-Options", "nosniff");
        headers.TryAdd("X-Frame-Options", "SAMEORIGIN");
        headers.TryAdd("Referrer-Policy", "no-referrer");
        headers.TryAdd("Content-Security-Policy", "default-src 'self'; object-src 'none'; frame-ancestors 'self'; base-uri 'self'; frame-src 'self'");
    }
}
