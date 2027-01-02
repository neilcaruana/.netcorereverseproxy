using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;

namespace ReverseProxyServer.Web.Services;

public static class DashboardApi
{
    public static void MapDashboardApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/dashboard").RequireAuthorization();
        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });

        api.MapGet("/config", (HttpContext context, IConfiguration configuration, IAntiforgery antiforgery, IOptionsMonitor<DatabaseSettings> settings) =>
        {
            var database = settings.CurrentValue;
            return Results.Ok(new
            {
                mapboxAccessToken = configuration["Mapbox:AccessToken"],
                serverCountryCode = configuration["ServerLocation:CountryCode"] ?? "MT",
                serverTime = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                antiforgeryToken = antiforgery.GetAndStoreTokens(context).RequestToken,
                database = new { database.Path, database.ReleasePath, database.DebugPath },
                runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                os = System.Runtime.InteropServices.RuntimeInformation.OSDescription
            });
        });

        api.MapGet("/statistics", async (DateTime from, DateTime to, bool? hideLocalTraffic, DashboardDataService service) =>
        {
            if (from > to) return Results.BadRequest("The start date must not be after the end date.");
            var connections = service.GetConnectionStatsAsync(from, to, hideLocalTraffic == true);
            var ips = service.GetUniqueIPsCountAsync(from, to, hideLocalTraffic);
            var ports = service.GetUniquePortsCountAsync(from, to, hideLocalTraffic);
            var top = service.GetTopConnectionAsync(from, to, hideLocalTraffic == true);
            var bandwidth = service.GetBandwidthStatsAsync(from, to, hideLocalTraffic == true);
            var countries = service.GetDistinctCountriesAsync(from, to, hideLocalTraffic == true);
            var searchCount = service.GetTotalConnectionDataCountAsync();
            await Task.WhenAll(connections, ips, ports, top, bandwidth, countries, searchCount);
            return Results.Ok(new { connections = await connections, ips = await ips, ports = await ports,
                top = await top, bandwidth = await bandwidth,
                countries = await countries, searchCount = await searchCount });
        });

        api.MapGet("/statistics/connections", async (DateTime from, DateTime to, bool? hideLocalTraffic, DashboardDataService service) =>
            from > to ? Results.BadRequest("The start date must not be after the end date.") : Results.Ok(new { value = await service.GetConnectionStatsAsync(from, to, hideLocalTraffic == true) }));
        api.MapGet("/statistics/top", async (DateTime from, DateTime to, bool? hideLocalTraffic, DashboardDataService service) =>
            from > to ? Results.BadRequest("The start date must not be after the end date.") : Results.Ok(new { value = await service.GetTopConnectionAsync(from, to, hideLocalTraffic == true) }));
        api.MapGet("/statistics/bandwidth", async (DateTime from, DateTime to, bool? hideLocalTraffic, DashboardDataService service) =>
            from > to ? Results.BadRequest("The start date must not be after the end date.") : Results.Ok(new { value = await service.GetBandwidthStatsAsync(from, to, hideLocalTraffic == true) }));
        api.MapGet("/statistics/ips", async (DateTime from, DateTime to, bool? hideLocalTraffic, DashboardDataService service) =>
            from > to ? Results.BadRequest("The start date must not be after the end date.") : Results.Ok(new { value = await service.GetUniqueIPsCountAsync(from, to, hideLocalTraffic) }));
        api.MapGet("/statistics/ports", async (DateTime from, DateTime to, bool? hideLocalTraffic, DashboardDataService service) =>
            from > to ? Results.BadRequest("The start date must not be after the end date.") : Results.Ok(new { value = await service.GetUniquePortsCountAsync(from, to, hideLocalTraffic) }));
        api.MapGet("/statistics/countries", async (DateTime from, DateTime to, bool? hideLocalTraffic, DashboardDataService service) =>
            from > to ? Results.BadRequest("The start date must not be after the end date.") : Results.Ok(new { value = await service.GetDistinctCountriesAsync(from, to, hideLocalTraffic == true) }));
        api.MapGet("/statistics/search-count", async (DashboardDataService service) =>
            Results.Ok(new { value = await service.GetTotalConnectionDataCountAsync() }));

        api.MapGet("/connections", async (DateTime from, DateTime to, int page, int pageSize,
            string? type, string? address, string? remotePort, string? localAddress, string? localPort,
            string? blacklisted, string? country, string? sort, bool? descending, bool? hideLocalTraffic, DashboardDataService service) =>
        {
            if (from > to || page < 1 || page > 1000000 || pageSize is < 1 or > 200)
                return Results.BadRequest("Invalid date range or pagination.");
            if (new[] { type, address, remotePort, localAddress, localPort, blacklisted, country, sort }.Any(value => value?.Length > 256))
                return Results.BadRequest("A filter is too long.");
            var filter = new ConnectionFilter { ProxyType = type, RemoteAddress = address, RemotePort = remotePort,
                LocalAddress = localAddress, LocalPort = localPort, IsBlacklisted = blacklisted,
                CountryCode = country, SortColumn = sort, SortDescending = descending ?? true, HideLocalTraffic = hideLocalTraffic == true };
            return Results.Ok(await service.GetConnectionsPagedAsync(from, to, page, pageSize, filter));
        });

        api.MapGet("/connections/{sessionId}/data", async (string sessionId, DashboardDataService service) =>
            sessionId.Length > 256 ? Results.BadRequest("Invalid session identifier.") : Results.Ok(await service.GetConnectionDataAsync(sessionId)));
        api.MapGet("/ips/{ip}", async (string ip, DashboardDataService service) =>
            !IPAddress.TryParse(ip, out _) ? Results.BadRequest("Invalid IP address.") : Results.Ok(await service.GetIPDetailsAsync(ip)));
        api.MapGet("/ips/{ip}/country", async (string ip, DashboardDataService service) =>
            !IPAddress.TryParse(ip, out _) ? Results.BadRequest("Invalid IP address.") : Results.Ok(new { countryCode = await service.GetCountryCodeForIPAsync(ip) }));
        api.MapGet("/ports/{port:long}", (long port, PortLookupService service) =>
            port is < 0 or > 65535 ? Results.BadRequest("Invalid port.") : Results.Ok(new { info = service.GetPortInfo(port) }));
        api.MapGet("/countries", async (DateTime from, DateTime to, bool? hideLocalTraffic, DashboardDataService service) =>
            from > to ? Results.BadRequest("The start date must not be after the end date.") : Results.Ok(await service.GetConnectionCountsByCountryAsync(from, to, hideLocalTraffic == true)));
        api.MapGet("/database", (IOptionsMonitor<DatabaseSettings> settings) =>
        {
            var path = settings.CurrentValue.Path;
            return Results.Ok(new { sizeBytes = !string.IsNullOrEmpty(path) && File.Exists(path) ? (long?)new FileInfo(path).Length : null });
        });

        api.MapGet("/search", async (string q, int page, string? sort, DateTime? from, DateTime? to, DashboardDataService service) =>
        {
            if (string.IsNullOrWhiteSpace(q) || q.Length > 1024 || page < 1 || page > 1000000 ||
                from.HasValue != to.HasValue || (from.HasValue && from > to))
                return Results.BadRequest("Invalid search, date range, or page.");
            if (!Enum.TryParse<SearchSortOrder>(sort ?? "Relevance", true, out var order) || !Enum.IsDefined(order))
                return Results.BadRequest("Invalid search sort order.");
            return Results.Ok(await service.SearchConnectionDataAsync(q, page, 24, order, from, to));
        });
        api.MapGet("/search/{id:long}/metadata", async (long id, DashboardDataService service) =>
        {
            if (id < 1) return Results.BadRequest("Invalid record identifier.");
            var result = await service.GetSearchResultMetadataAsync(id);
            return result is null ? Results.NotFound("Record metadata not found.") : Results.Ok(result);
        });
        api.MapGet("/search/{id:long}/raw", async (long id, DashboardDataService service) =>
        {
            if (id < 1) return Results.BadRequest("Invalid record identifier.");
            var result = await service.GetConnectionDataRawAsync(id);
            return result is null ? Results.NotFound("Record data not found.") : Results.Ok(result);
        });
        api.MapGet("/search/{id:long}/highlighted", async (long id, string q, DashboardDataService service) =>
        {
            if (id < 1 || string.IsNullOrWhiteSpace(q) || q.Length > 1024) return Results.BadRequest("Invalid search or record identifier.");
            var result = await service.GetHighlightedDataAsync(id, q);
            return result is null ? Results.NotFound("Matching record data not found.") : Results.Ok(result);
        });

        api.MapPost("/database/{target}", async (string target, HttpContext context, IAntiforgery antiforgery, IOptionsMonitor<DatabaseSettings> settings) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException) { return Results.BadRequest("Invalid request verification token."); }
            var database = settings.CurrentValue;
            var path = target switch { "Release" => database.ReleasePath, "Debug" => database.DebugPath, _ => null };
            if (string.IsNullOrWhiteSpace(path)) return Results.BadRequest("Invalid or unconfigured database selection.");
            database.Path = path;
            return Results.Ok(new { database.Path });
        });
    }
}
