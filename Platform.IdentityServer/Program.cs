using Duende.IdentityServer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TrailRent.IdentityServer;
using TrailRent.IdentityServer.Data;
using TrailRent.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// Separate database "IdentityServerDb" (its own SQL Server in AppHost) — isolated from the business databases.
var connectionString = builder.Configuration.GetConnectionString("IdentityServerDb")
    ?? "Server=localhost,1433;Database=IdentityServerDb;User Id=sa;Password=Design_Time1;TrustServerCertificate=True";
var migrationsAssembly = typeof(Program).Assembly.GetName().Name;

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(migrationsAssembly).EnableRetryOnFailure()));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.AddIdentityServer(options =>
    {
        options.Events.RaiseErrorEvents = true;
        options.Events.RaiseFailureEvents = true;
        options.Events.RaiseSuccessEvents = true;
        options.EmitStaticAudienceClaim = false;
        options.UserInteraction.LoginUrl = "/Account/Login";
        options.UserInteraction.LogoutUrl = "/Account/Logout";
        // Development runs on plain http://localhost:5000; SameSite=None would require Secure cookies.
        options.Authentication.CookieSameSiteMode = SameSiteMode.Lax;
    })
    .AddAspNetIdentity<ApplicationUser>()
    // Clients, ClientSecrets, ApiResources, ApiScopes, IdentityResources.
    .AddConfigurationStore(options =>
        options.ConfigureDbContext = b => b.UseSqlServer(connectionString,
            sql => sql.MigrationsAssembly(migrationsAssembly).EnableRetryOnFailure()))
    // PersistedGrants (refresh tokens, codes), DeviceCodes, Keys.
    .AddOperationalStore(options =>
    {
        options.ConfigureDbContext = b => b.UseSqlServer(connectionString,
            sql => sql.MigrationsAssembly(migrationsAssembly).EnableRetryOnFailure());
        options.EnableTokenCleanup = true;
    });

builder.Services.AddControllersWithViews();

var app = builder.Build();

await SeedData.EnsureSeededAsync(app.Services, app.Configuration);

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Home/Error");
app.UseStaticFiles();
app.UseRouting();
app.UseIdentityServer(); // includes UseAuthentication
app.UseAuthorization();
app.MapDefaultControllerRoute();
app.MapDefaultEndpoints();
app.Run();
