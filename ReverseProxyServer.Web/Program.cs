using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.JSInterop;
using ReverseProxyServer.Web.Components;
using ReverseProxyServer.Web.Hubs;
using ReverseProxyServer.Web.Security;
using ReverseProxyServer.Web.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables(prefix: "REVERSEPROXY_");
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
var allowedUsers = builder.Configuration.GetSection("Authentication:AllowedUsers").Get<string[]>() ?? [];
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
var googleConfigured = !string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret) &&
    allowedUsers.Any(user => !string.IsNullOrWhiteSpace(user));
var isDevelopment = builder.Environment.IsDevelopment();
var keyRingPath = builder.Configuration["DataProtection:KeyRingPath"]
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ReverseProxyServer", "DataProtection");
Directory.CreateDirectory(keyRingPath);
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("ReverseProxyServer.Web")
    .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));
if (OperatingSystem.IsWindows()) dataProtection.ProtectKeysWithDpapi(true);

var authentication = builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
})
.AddCookie(options =>
{
    options.Cookie.Name = isDevelopment ? "ReverseProxyServer.Auth" : "__Host-ReverseProxyServer.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.Path = "/";
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.Cookie.MaxAge = options.ExpireTimeSpan;
    options.SlidingExpiration = true;
    options.Events.OnValidatePrincipal = async context =>
    {
        var email = context.Principal?.FindFirstValue(ClaimTypes.Email);
        if (!googleConfigured || string.IsNullOrWhiteSpace(email) || !allowedUsers.Contains(email, StringComparer.OrdinalIgnoreCase))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    };
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/hubs") || context.Request.Path.StartsWithSegments("/_blazor"))
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        else
            context.Response.Redirect("/?returnUrl=" + Uri.EscapeDataString(context.Request.Path + context.Request.QueryString));
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
if (googleConfigured)
{
    authentication.AddGoogle(options =>
    {
        options.ClientId = googleClientId!;
        options.ClientSecret = googleClientSecret!;
        options.SaveTokens = false;
        options.Events.OnCreatingTicket = context =>
        {
            var email = context.Principal?.FindFirstValue(ClaimTypes.Email);
            var verified = (context.User.TryGetProperty("verified_email", out var verifiedEmail) || context.User.TryGetProperty("email_verified", out verifiedEmail))
                && verifiedEmail.ValueKind == JsonValueKind.True;
            if (!verified || string.IsNullOrWhiteSpace(email) || !allowedUsers.Contains(email, StringComparer.OrdinalIgnoreCase))
                context.Fail("This Google account is not allowed to access the dashboard.");
            return Task.CompletedTask;
        };
        options.Events.OnRemoteFailure = context =>
        {
            context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GoogleAuthentication")
                .LogWarning("Google sign-in failed or the account was not allowed.");
            context.Response.Redirect("/?authError=sign-in-failed");
            context.HandleResponse();
            return Task.CompletedTask;
        };
    });
}
authentication.AddScheme<AuthenticationSchemeOptions, PublisherAuthenticationHandler>(PublisherAuthenticationHandler.SchemeName, _ => { });

builder.Services.AddAuthorization(options => options.AddPolicy("ProxyPublisher", policy => policy
    .AddAuthenticationSchemes(PublisherAuthenticationHandler.SchemeName)
    .RequireAuthenticatedUser()));
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddSignalR();
builder.Services.AddSingleton<ProxyEventRelay>();

// Register the dashboard data service with logging decorator
builder.Services.AddScoped<DashboardDataService>();
builder.Services.AddScoped<IDashboardDataService>(sp =>
    new LoggingDashboardDataService(
        sp.GetRequiredService<DashboardDataService>(),
        sp.GetRequiredService<IJSRuntime>()));

// Register the port lookup service (singleton — loads IANA CSV once into memory)
builder.Services.AddSingleton<PortLookupService>();

// Configure database path from appsettings
builder.Services.Configure<DatabaseSettings>(builder.Configuration.GetSection("Database"));
builder.Services.AddHttpsRedirection(options => options.HttpsPort = 443);
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

var app = builder.Build();
app.UseDashboardSecurityHeaders();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

if (!googleConfigured)
    app.Logger.LogWarning("Google authentication or the allowed-user list is not configured; dashboard sign-in is disabled.");
if (string.IsNullOrWhiteSpace(builder.Configuration["ProxyEvents:PublisherKey"]))
    app.Logger.LogWarning("ProxyEvents:PublisherKey is missing; live-event publishers will be rejected.");

app.MapGet("/api/auth/me", (HttpContext context, IAntiforgery antiforgery) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(new
    {
        isAuthenticated = context.User.Identity?.IsAuthenticated == true,
        name = context.User.FindFirstValue(ClaimTypes.Name),
        email = context.User.FindFirstValue(ClaimTypes.Email),
        antiforgeryToken = antiforgery.GetAndStoreTokens(context).RequestToken
    });
}).AllowAnonymous();

app.MapGet("/api/auth/login", (string? returnUrl) =>
{
    if (!googleConfigured)
        return Results.Problem("Google authentication is not configured. Contact the dashboard administrator.", statusCode: StatusCodes.Status503ServiceUnavailable);
    return Results.Challenge(new AuthenticationProperties
    {
        RedirectUri = IsLocalReturnUrl(returnUrl) ? returnUrl! : "/",
        IsPersistent = true
    }, [GoogleDefaults.AuthenticationScheme]);
}).AllowAnonymous();

app.MapPost("/api/auth/logout", async (HttpContext context, IAntiforgery antiforgery) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest("Invalid request verification token."); }
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.NoContent();
}).RequireAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .RequireAuthorization();

app.MapDashboardApi();
app.MapHub<ProxyEventHub>("/hubs/proxy-events", options => options.CloseOnAuthenticationExpiration = true).RequireAuthorization();
app.MapHub<ProxyEventPublisherHub>("/hubs/proxy-events/publish").RequireAuthorization("ProxyPublisher");
app.MapGet("/", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-cache";
    var indexPath = Path.Combine(app.Environment.WebRootPath, "preview", "index.html");
    return File.Exists(indexPath)
        ? Results.File(indexPath, "text/html; charset=utf-8")
        : Results.Problem("Dashboard assets are missing. Build the client application before starting the dashboard.", statusCode: StatusCodes.Status503ServiceUnavailable);
});
app.MapGet("/preview", (HttpContext context) => Results.Redirect("/preview/index.html" + context.Request.QueryString));

app.Run();

static bool IsLocalReturnUrl(string? url) =>
    !string.IsNullOrWhiteSpace(url) && url[0] == '/' &&
    !url.StartsWith("//", StringComparison.Ordinal) && !url.StartsWith("/\\", StringComparison.Ordinal) &&
    !url.Any(char.IsControl);
