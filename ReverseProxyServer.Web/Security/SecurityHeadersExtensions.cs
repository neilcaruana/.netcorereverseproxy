namespace ReverseProxyServer.Web.Security;

public static class SecurityHeadersExtensions
{
    private const string ContentSecurityPolicy = "default-src 'self'; " +
        "base-uri 'self'; object-src 'none'; frame-ancestors 'none'; form-action 'self'; " +
        "script-src 'self' https://api.mapbox.com https://cdn.jsdelivr.net; " +
        "style-src 'self' 'unsafe-inline' https://api.mapbox.com https://cdn.jsdelivr.net; " +
        "img-src 'self' data: blob:; font-src 'self' https://cdn.jsdelivr.net; " +
        "connect-src 'self' https://api.mapbox.com https://events.mapbox.com https://*.tiles.mapbox.com; " +
        "worker-src 'self' blob:";

    public static void UseDashboardSecurityHeaders(this WebApplication app)
    {
        var policyHeader = app.Configuration.GetValue<bool>("SecurityHeaders:EnforceContentSecurityPolicy")
            ? "Content-Security-Policy"
            : "Content-Security-Policy-Report-Only";
        var isDevelopment = app.Environment.IsDevelopment();

        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.Remove("Server");
                headers.Remove("X-Powered-By");
                if (!isDevelopment) headers[policyHeader] = ContentSecurityPolicy;
                headers["X-Frame-Options"] = "DENY";
                headers["X-Content-Type-Options"] = "nosniff";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers["Permissions-Policy"] = "accelerometer=(), autoplay=(), camera=(), display-capture=(), encrypted-media=(), fullscreen=(self), gamepad=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), midi=(), payment=(), publickey-credentials-get=(), serial=(), usb=(), xr-spatial-tracking=()";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                headers["Cross-Origin-Resource-Policy"] = "same-origin";
                headers["Origin-Agent-Cluster"] = "?1";
                headers["X-DNS-Prefetch-Control"] = "off";
                headers["X-Download-Options"] = "noopen";
                headers["X-Permitted-Cross-Domain-Policies"] = "none";
                headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
                return Task.CompletedTask;
            });
            await next(context);
        });
    }
}