using Duende.IdentityServer;
using Microsoft.AspNetCore.Authorization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Server;
using Server.Authorization;
using Server.Services;
using SSO.Application.Abstractions;
using SSO.Domain.Identity;
using SSO.Infrastructure;
using SSO.Infrastructure.Persistence;
using SSO.Infrastructure.Seeding;

var builder = WebApplication.CreateBuilder(args);

var isDevelopment = builder.Environment.IsDevelopment();

// Outside Development every secret must come from configuration (env / secret store):
// falling back to a value that is published in this repository would be a backdoor.
string RequiredSetting(string key, string devFallback) =>
    builder.Configuration[key] is { Length: > 0 } value ? value
    : isDevelopment ? devFallback
    : throw new InvalidOperationException($"Configuration '{key}' is required outside Development.");

// Render sets RENDER_EXTERNAL_URL to the service's public address, so no manual setting is needed there.
var authority = (builder.Configuration["Oidc:Authority"]
    ?? builder.Configuration["RENDER_EXTERNAL_URL"]
    ?? "https://localhost:5001").TrimEnd('/');
var bffClientId = builder.Configuration["Oidc:ClientId"] ?? "fundadmin-bff";
var bffClientSecret = RequiredSetting("Oidc:ClientSecret", "fundadmin-bff-dev-secret");
var adminEmail = builder.Configuration["Admin:Email"] ?? "admin@fundadmin.local";
var adminPassword = RequiredSetting("Admin:Password", "Admin#FundAdmin2026!");
var duendeLicenseKey = builder.Configuration["Duende:LicenseKey"];

// Dev-only handler that accepts the local self-signed cert on the BFF back channel.
static HttpClientHandler DevBackchannelHandler() => new()
{
    ServerCertificateCustomValidationCallback =
        HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
};

// =========================================================================
// 1. PERSISTENCE + IDENTITY
//    SsoDbContext (PostgreSQL) + the audit interceptor are registered by
//    AddSsoInfrastructure. ASP.NET Core Identity is layered on top here, in the
//    host, because SignInManager lives in the ASP.NET Core shared framework.
//    AddIdentityCore (NOT AddIdentity) is used on purpose: it does not register
//    cookie schemes, so the BFF "cookie"/"oidc" schemes below are left intact.
// =========================================================================
builder.Services.AddSsoInfrastructure(builder.Configuration);

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        // Password policy (NIST-aligned). Tune per the security baseline.
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;

        // Adaptive lockout / brute-force protection.
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;

        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedAccount = false; // dev; tighten in prod
    })
    .AddRoles<ApplicationRole>()
    .AddEntityFrameworkStores<SsoDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

// Protects per-user TOTP secrets at rest. The key ring lives in the database because
// the container file system is wiped on every restart, which would make every
// enrolled MFA secret unreadable. Long term, escrow these keys to an HSM / Vault
// (architecture §6.3).
builder.Services.AddDataProtection()
    .PersistKeysToDbContext<SsoDbContext>()
    .SetApplicationName("SSO-PROJECT");

// Audit context (who/where) resolved from the current request.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuditContextProvider, HttpContextAuditContextProvider>();

// =========================================================================
// 2. IDENTITYSERVER (interactive IdP)
//    Users now come from ASP.NET Core Identity; claims (role + permission) are
//    issued by SsoProfileService. The "idsrv" cookie remains the IdP session.
// =========================================================================
var identityServerBuilder = builder.Services.AddIdentityServer(options =>
    {
        options.IssuerUri = authority;
        options.LicenseKey = duendeLicenseKey;
        options.Authentication.CookieAuthenticationScheme =
            IdentityServerConstants.DefaultCookieAuthenticationScheme; // "idsrv"

        // Automatic key management is off everywhere: it keeps its keys on the file
        // system, which a container loses on restart (every issued token would turn
        // invalid). Development uses a developer key; other environments load a
        // fixed RSA key from configuration.
        options.KeyManagement.Enabled = false;
    })
    .AddInMemoryIdentityResources(Config.IdentityResources)
    .AddInMemoryApiScopes(Config.ApiScopes)
    .AddInMemoryClients(Config.Clients(bffClientSecret, authority))
    .AddProfileService<SsoProfileService>();

var signingKeyPem = builder.Configuration["IdentityServer:SigningKeyPem"];
if (!string.IsNullOrWhiteSpace(signingKeyPem))
{
    // .env files and dashboards that only take single-line values get the PEM base64-encoded.
    if (!signingKeyPem.Contains("-----BEGIN", StringComparison.Ordinal))
        signingKeyPem = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(signingKeyPem.Trim()));
    var rsa = RSA.Create();
    rsa.ImportFromPem(signingKeyPem);
    identityServerBuilder.AddSigningCredential(
        new RsaSecurityKey(rsa) { KeyId = builder.Configuration["IdentityServer:SigningKeyId"] ?? "sso-signing-1" },
        SecurityAlgorithms.RsaSha256);
}
else if (isDevelopment)
{
    identityServerBuilder.AddDeveloperSigningCredential(); // creates/loads tempkey.jwk
}
else
{
    throw new InvalidOperationException(
        "Configuration 'IdentityServer:SigningKeyPem' (RSA private key, PEM) is required outside Development.");
}

// =========================================================================
// 3. BFF AUTHENTICATION (Backend-for-Frontend) — unchanged, proven wiring.
// =========================================================================
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = "cookie";
        options.DefaultChallengeScheme = "oidc";
        options.DefaultSignOutScheme = "oidc";
    })
    .AddCookie("cookie", options =>
    {
        options.Cookie.Name = "__Host-fundadmin-bff";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
    })
    .AddOpenIdConnect("oidc", options =>
    {
        options.Authority = authority;
        options.ClientId = bffClientId;
        options.ClientSecret = bffClientSecret;

        options.ResponseType = "code";
        options.ResponseMode = "query";
        options.UsePkce = true;

        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");
        options.Scope.Add("fundadmin.api");
        options.Scope.Add("offline_access");

        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = true;

        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "name";
        options.TokenValidationParameters.RoleClaimType = "role";

        // Only the local self-signed certificate needs this; elsewhere the back
        // channel validates TLS normally.
        if (isDevelopment)
            options.BackchannelHttpHandler = DevBackchannelHandler();
    });

builder.Services.AddBff(options => options.LicenseKey = duendeLicenseKey).AddServerSideSessions();

// Behind Cloudflare, TLS ends at the edge and the Worker forwards plain HTTP to the
// container. The Worker overwrites the X-Forwarded-* headers and is the container's
// only ingress, so they can be trusted without a proxy allow-list.
var trustForwardedHeaders = builder.Configuration.GetValue<bool>("ForwardedHeaders:Enabled");
if (trustForwardedHeaders)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
            | ForwardedHeaders.XForwardedProto
            | ForwardedHeaders.XForwardedHost;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

// Permission-based authorization: [Authorize(Policy = "perm:<code>")].
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddAuthorization();

builder.Services.AddSingleton<TotpService>();
builder.Services.AddSingleton<LoginStateProtector>();
builder.Services.AddControllers();
builder.Services.AddRazorPages();

var app = builder.Build();

// =========================================================================
// 4. DATABASE MIGRATE + SEED (apply schema, seed permissions/roles/menus/admin)
// =========================================================================
await using (var scope = app.Services.CreateAsyncScope())
{
    var sp = scope.ServiceProvider;
    var logger = sp.GetRequiredService<ILogger<Program>>();
    try
    {
        await sp.GetRequiredService<SsoDbContext>().Database.MigrateAsync();

        var seeder = sp.GetRequiredService<DbSeeder>();
        await seeder.SeedAsync(adminEmail, adminPassword);
    }
    catch (Exception ex)
    {
        logger.LogError(ex,
            "Database migrate/seed failed. Verify the 'Sso' connection string points at a reachable PostgreSQL database and that migrations exist.");
        throw;
    }
}

// =========================================================================
// 5. MIDDLEWARE PIPELINE
// =========================================================================

// First, so scheme/host/client IP are correct for everything below (cookies, OIDC
// redirect URIs, audit IP).
if (trustForwardedHeaders)
    app.UseForwardedHeaders();

// Security headers (defense-in-depth). CSP tuned for Blazor WASM.
// In Development we widen connect-src so VS Browser Link / hot-reload websockets
// (ws/wss to random localhost ports) are not blocked; production stays strict.
var connectSrc = isDevelopment
    ? "'self' ws: wss: http://localhost:* https://localhost:*"
    : "'self'";

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Cross-Origin-Opener-Policy"] = "same-origin";
    headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "script-src 'self' 'wasm-unsafe-eval'; " +
        "style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; " +
        $"connect-src {connectSrc}; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";
    await next();
});

if (!app.Environment.IsDevelopment())
    app.UseHsts();

app.UseBlazorFrameworkFiles();
app.UseStaticFiles();

app.UseRouting();

app.UseIdentityServer(); // runs UseAuthentication
app.UseBff();
app.UseAuthorization();

app.MapBffManagementEndpoints();
app.MapRazorPages();
app.MapControllers().AsBffApiEndpoint();
app.MapFallbackToFile("index.html");

app.Run();
