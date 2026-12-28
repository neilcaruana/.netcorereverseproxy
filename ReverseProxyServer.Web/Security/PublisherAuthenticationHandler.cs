using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ReverseProxyServer.Web.Security;

public sealed class PublisherAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ProxyPublisher";
    public const string HeaderName = "X-Proxy-Publisher-Key";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var configuredKey = configuration["ProxyEvents:PublisherKey"];
        if (!Request.Headers.TryGetValue(HeaderName, out var suppliedKeys) || suppliedKeys.Count != 1)
            return Task.FromResult(AuthenticateResult.NoResult());
        if (!Request.IsHttps && !(Context.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote) &&
                                  Context.Connection.LocalIpAddress is { } local && IPAddress.IsLoopback(local)))
            return Task.FromResult(AuthenticateResult.Fail("Publisher connections require HTTPS or loopback."));

        if (string.IsNullOrWhiteSpace(configuredKey) || !string.Equals(configuredKey, suppliedKeys[0], StringComparison.Ordinal))
            return Task.FromResult(AuthenticateResult.Fail("Invalid publisher credentials."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "proxy-publisher")], SchemeName);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
