using Duende.IdentityServer.EntityFramework.DbContexts;
using Duende.IdentityServer.EntityFramework.Mappers;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TrailRent.IdentityServer.Data;

namespace TrailRent.IdentityServer;

/// <summary>Applies the migrations of all three contexts and seeds configuration, roles and test users.</summary>
public static class SeedData
{
    private static readonly (string UserName, string Role)[] TestUsers =
        [("alice", "admin"), ("john.manager", "manager"), ("bob", "user"), ("guest", "guest")];

    public static async Task EnsureSeededAsync(IServiceProvider services, IConfiguration configuration)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        await sp.GetRequiredService<PersistedGrantDbContext>().Database.MigrateAsync();
        var config = sp.GetRequiredService<ConfigurationDbContext>();
        await config.Database.MigrateAsync();
        await sp.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();

        await SeedConfigurationAsync(config, configuration);
        await SeedUsersAsync(sp, configuration["SeedUsers:Password"]);
    }

    private static async Task SeedConfigurationAsync(ConfigurationDbContext db, IConfiguration configuration)
    {
        // Insert-if-missing keeps manual changes made in the database across restarts.
        foreach (var client in Config.Clients(configuration))
            if (!await db.Clients.AnyAsync(c => c.ClientId == client.ClientId))
                db.Clients.Add(client.ToEntity());
        foreach (var resource in Config.IdentityResources)
            if (!await db.IdentityResources.AnyAsync(r => r.Name == resource.Name))
                db.IdentityResources.Add(resource.ToEntity());
        foreach (var scope in Config.ApiScopes)
            if (!await db.ApiScopes.AnyAsync(s => s.Name == scope.Name))
                db.ApiScopes.Add(scope.ToEntity());
        foreach (var resource in Config.ApiResources)
            if (!await db.ApiResources.AnyAsync(r => r.Name == resource.Name))
                db.ApiResources.Add(resource.ToEntity());
        await db.SaveChangesAsync();
    }

    private static async Task SeedUsersAsync(IServiceProvider sp, string? password)
    {
        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in TestUsers.Select(u => u.Role))
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));

        if (string.IsNullOrWhiteSpace(password)) return;
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var (userName, role) in TestUsers)
        {
            if (await users.FindByNameAsync(userName) is not null) continue;
            var user = new ApplicationUser { UserName = userName, Email = $"{userName}@trailrent.local", EmailConfirmed = true, DisplayName = userName };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
                throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(user, role);
        }
    }
}
