using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TrailRent.IdentityServer.Data;

public class ApplicationUser : IdentityUser
{
    public string? DisplayName { get; set; }
}

/// <summary>ASP.NET Identity tables of IdentityServer (AspNetUsers, AspNetRoles, AspNetUserRoles, AspNetUserClaims).</summary>
public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options);
