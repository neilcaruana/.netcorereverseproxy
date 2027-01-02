# .NET Core Reverse Proxy
A high-performance TCP reverse proxy and honeypot built in C# on .NET 11. Designed for both traffic forwarding and honeypot monitoring, it captures and logs all connection activity in real-time to a local SQLite database.

## Features
* **Forward Proxy** — Relays TCP traffic to configured target hosts with full request/response capture
* **Honeypot Mode** — Listens on configurable port ranges, captures attacker payloads, and drops connections
* **Sentinel Mode** — Automatically listens on all 65,000 ports for maximum security coverage
* **AbuseIPDB Integration** — Cross-references connecting IPs against the AbuseIPDB threat database and auto-blacklists threats
* **Real-time Dashboard** — Vue 3 and PrimeVue 4 UI with SignalR-powered live event streaming, a World View country heatmap, and optional live connection animations
* **SQLite Storage** — All connections, IP history, and abuse data persisted locally
* **Composite Logging** — Console, file, and SignalR logger outputs running simultaneously
* **Async I/O** — Leverages async/await and System.IO.Pipelines for efficient network operations
* **Duplex Streaming** — Real-time bidirectional data capture with interception and logging
* **Cancellation Support** — Graceful shutdown with proper cleanup

## Configuration
Listening endpoints are configured through `appsettings.json`. Each entry in `EndPoints` defines a proxy type, listening address, and port range. Set `TargetHost` and `TargetPort` only for forwarding endpoints.

Each honeypot endpoint accepts one port or one inclusive range. To skip ports already in use on the host, split the range into separate endpoint entries on either side of those ports, as in the Release configuration.

The Release honeypot config covers 49,138 TCP ports below 49152 on `192.168.1.100`, excluding the web proxy ports and the ports reserved for other services in this setup. This config does not change modem forwarding or firewall rules. Before forwarding a range, confirm the honeypot owns those listeners.

The `DashboardUrl` setting points to the dashboard's SignalR hub for real-time event streaming. Startup validates this optional setting along with the proxy configuration. If `DashboardUrl` is blank or cannot be used for publishing, the console logs a warning and starts the proxy without live-event publishing.

### Dashboard hosting

The web dashboard does not hard-code a production address: when published to IIS, configure its IP address, port and host name in the IIS site bindings. Install the matching .NET Hosting Bundle and use an application pool with no managed code. A binding cannot share an IP and port already held by the proxy; for example, IIS can listen on ports 81 and 444 while the proxy listens on ports 80 and 443. Configure an HTTPS IIS binding with a certificate for the dashboard hostname. The TCP proxy forwards traffic to its configured target, where IIS selects a site by host name. Production HTTP requests redirect to HTTPS on public port 443; the development profiles remain HTTP.

To redirect at IIS before the application handles requests, add a site-level URL Rewrite rule matching HTTP requests and redirecting to the public HTTPS hostname on port 443, preserving the path and query string. Keep IIS's Require SSL option disabled on the HTTP binding so the redirect can run instead of returning HTTP 403.

Production HTTPS responses use one-year HSTS with `includeSubDomains`. Dashboard API responses with connection data use `Cache-Control: no-store`, and the IIS publish configuration hides the server banner. The dashboard Content Security Policy (CSP) defaults to browser report-only mode; review browser console violations for the Vue dashboard, authenticated SignalR, World View, and `/legacy`. After verifying those flows in a production-mode environment, set `REVERSEPROXY_SecurityHeaders__EnforceContentSecurityPolicy=true` to enforce it.

Configure the console's `DashboardUrl` to a trusted HTTPS URL that reaches the IIS dashboard's viewer hub, including the host name and port required by its binding (for example, `https://proxy.example.com:444/hubs/proxy-events` when connecting directly to IIS, or `https://proxy.example.com/hubs/proxy-events` through the proxy). The console appends `/publish` for the separate publisher hub. Ensure that name resolves to the server from the console process and that its certificate is trusted. HTTP is accepted for publishing only when both ends use loopback. Set the dashboard's `Database:Path` to the proxy database and grant the IIS application pool identity the necessary access to it and its directory.

Under `ReverseProxyServer.Console`, use `Config\Debug\appsettings.json` for Debug and `Config\Release\appsettings.json` for Release and production. The build copies the selected file next to the executable as `appsettings.json`. Set `DashboardUrl` to `http://localhost:5100/hubs/proxy-events` for local development and to `https://proxy.neilcaruana.com/hubs/proxy-events` for the current IIS deployment. The Vite launch profile does not change IIS bindings.

The default dashboard at `/` uses Vue 3 and the free PrimeVue 4 components with the MIT-licensed Aura theme pinned to `@primeuix/themes` 1.2.5, as described in [design.md](design.md). Country flags in the connection log are bundled locally using the MIT-licensed `flag-icons` package. Existing dashboard query links remain supported. The previous Blazor dashboard remains available at `/legacy`; `/preview/` also continues to serve the Vue dashboard.

For local development, install Node.js 22.12 or newer and run `npm ci` in `ReverseProxyServer.Web\ClientApp` once and after dependency changes. Start the web project with Visual Studio's **Vite** profile (F5), or run `dotnet run --project ReverseProxyServer.Web --launch-profile Vite` and open `http://localhost:5100/`. ASP.NET Core starts Vite and redirects the browser to `http://localhost:5173/` for hot reload; API, sign-in and SignalR requests are forwarded to ASP.NET Core on port 5100. No frontend build is needed for development.

Publishing requires Node.js. It runs `npm ci` from the lockfile and builds the frontend in a clean intermediate directory, without changing local dependencies or development assets. IIS receives minified, hashed assets under `wwwroot\preview`. The authenticated dashboard loads after sign-in, and Vue's Mapbox scripts and styles load only when World View is opened.

The statistics cards, connection log, country filter and search count load independently. A slow or failed section does not prevent the others from appearing; refresh retries them for the selected date range. World View data and search results also load independently of the statistics.

Next to Total connections, the Blacklisted connections card shows the share of connections from currently blacklisted IPs, with the abbreviated connection count on the line below. Hover over the count to see the exact number.

The Source card shows the number of distinct known countries in the selected range, with distinct IP and port counts underneath.

Use the top-right menu for the signed-in account, Settings, theme and sign-out. Settings retains database selection, database size and connection log page size; Ctrl+Shift+D also opens it. The theme preference is saved in the browser. The World View map's Light and Dark buttons control the map style separately.

Open the header date range to choose a recent period, a calendar period, or **Select from calendar** for a custom start and end. The closed picker shows the duration badge and the selected preset name or date interval. Presets use the server clock, and weeks start on Monday. On phones, the picker scrolls internally when space is limited. Swipe the dashboard tabs sideways to reach sections that don't fit on screen.

**Settings → Hide local network traffic in dashboard totals and history** is on by default and remembered in the browser. It applies to the connection grid, headline statistics, and World View heatmap counts using the stored `Connections.IsLocal` flag. The proxy classifies the source address it sees once on accept using Kavalan's `IsPublicIpAddress`, so traffic rewritten by an upstream device to a local address is hidden too. Realtime and World View live animations do not use this setting. Realtime shows the events published at the console's current log level. No records are deleted; Search and the legacy dashboard remain unfiltered.

Realtime always uses the terminal view. It spans the full dashboard width, fills the remaining viewport below the navigation and feed controls, and scrolls independently.

New connections use random eight-character Base62 session IDs. Existing IDs are unchanged. Expanded grid payloads are looked up by session ID, regardless of the toggle. The Vue dashboard keeps database order except when exactly two payloads look like an HTTP/1.x response followed by its request. It shows the request first and labels the order as inferred. If local and non-local connections share a session ID, their payloads may appear together.

**Existing SQLite databases:** Before starting either upgraded app, stop the writers, take a SQLite-aware backup and execute [BackfillConnectionIsLocal.sql](ReverseProxyServer.Console/Resources/BackfillConnectionIsLocal.sql) once per database (including both Debug and Release if used). Run the whole script with stop-on-error enabled and commit pending changes in your SQLite tool if needed. It adds the column, marks existing connections and creates the index. New databases get the column and index from the seed script and do not need the backfill.

Hover over a connection row or tab into it to reveal **Filter by** and **Copy** icons next to the remote and local IPs and ports. Filtering sets the corresponding column filter without clearing the other filters.

Paging reuses the grid’s row elements and keeps the pager in place. Expanded details close when the new page is shown; payloads and row actions still use the connection shown in each row, not its position.

Expand All opens data-bearing rows on the current page together and loads uncached payloads with up to four requests in parallel. Each detail panel shows its own loading or error state. Collapse All cancels pending payload requests.

Click a connection row to select it without expanding it. Use the row's expand button, Enter, or Space to toggle its details. To navigate the connection log by keyboard, use Up/Down to select a row, Page Up/Down to move ten rows, and Left/Right to change pages. The current rows and pager stay visible until the new page is ready, then update immediately without a fade. When Page Up reaches the first row, the page scrolls to the top to show the dashboard header. The selected row stays highlighted without an outline around the grid. Navigation works on the Statistics page when the page or grid has focus, including after selecting the Statistics tab; inputs and other controls retain their normal shortcuts.

World View uses Mapbox GL JS and requires a public Mapbox access token. For local development, store it outside source control with `dotnet user-secrets set "Mapbox:AccessToken" "YOUR_PUBLIC_TOKEN" --project ReverseProxyServer.Web`. For IIS, configure the application pool environment variable `Mapbox__AccessToken`. Browser maps necessarily expose the public token; restrict its allowed URLs to the dashboard's host and grant only the required scopes. Do not commit the token. The heatmap uses Mapbox's hosted country vector tiles and connection counts for the selected date range; only IP addresses with country data are included. Click a colored country to view its filtered connections, switch between light and dark map styles, and share the current map position using the URL.

The World View toggle is outlined when it reads **Live: Off** and green when it reads **Live: On**. When enabled, it animates incoming connections with known country data toward the server country, using approximate country centers. Configure `ServerLocation:CountryCode` (or `ServerLocation__CountryCode` in IIS) as an ISO alpha-2 code; it defaults to `MT` (Malta). Live events require the console's `DashboardUrl` connection to the dashboard. Connections without available country data are not drawn, and animation volume is capped during busy periods.

### Dashboard authentication and live-event publishing

Dashboard users must sign in with a Google account listed in `Authentication:AllowedUsers`. The dashboard API, viewer hub and legacy dashboard require authentication; publisher credentials cannot be used to view dashboard data. An unconfigured Google client or empty allowlist does not grant access. Create a Google OAuth **web application** client and register the exact public callback URL, for example `https://your-dashboard-host/signin-google`. For local development also register `http://localhost:5173/signin-google` as an authorized redirect URI. Use the host and port seen by the browser, not the backend port or internal IIS port. Google account permissions and any OAuth consent-screen test-user requirements must also be configured in Google Cloud.

Set `Authentication:Google:ClientId`, `Authentication:Google:ClientSecret` and `Authentication:AllowedUsers:0` (and further numbered entries as needed) using .NET user secrets for development. Application-specific environment variables use the `REVERSEPROXY_` prefix, for example `REVERSEPROXY_Authentication__Google__ClientId` and `REVERSEPROXY_Authentication__Google__ClientSecret`; they override the corresponding unprefixed settings. Use these names for machine-level configuration to avoid conflicts with other applications. An application-pool-specific environment is preferable for restricting access to secrets; prefix those variables as well. Keep the client secret out of source control. Existing processes must be restarted with an updated environment to see changes. The default cookie lasts 14 days with sliding expiration. Changes to the allowlist take effect after the application restarts.

The proxy console publishes live events separately; Google sign-in is not used by the console. The publisher hub requires the `X-Proxy-Publisher-Key` HTTP header. Its name is fixed; configure only the key value. Set `ProxyEventsPublisherKey` in the console's configuration-specific settings file and put the exact same value under `ProxyEvents:PublisherKey` in the web application's settings or secret configuration. The existing GUID v7 can be used as-is; the web app compares the strings exactly and does not require a particular format. The web app still follows ASP.NET Core configuration precedence, so environment variables can override its settings file. Keep populated settings files out of source control, restrict file access to the respective service identities and administrators, and never put the key in the URL, browser code or logs. Restart both applications when rotating the key. If the key is missing or does not match, publishing is disabled or rejected; file and console logging continue.

The publisher endpoint shares the web application's listener. Forwarding that listener to the internet also makes the publisher URL reachable, even if direct access to the IIS port is firewalled. Where practical, use a private binding for the console and a trusted path-aware control that blocks the publisher route on the public binding. A separate binding alone does not block the route. A TCP proxy can make external requests appear to originate locally, so do not rely on source IP or firewall rules as the sole authentication.

Authentication cookies use a dedicated Data Protection key ring at `C:\ProgramData\ReverseProxyServer\DataProtection` by default on Windows, configurable with `DataProtection:KeyRingPath`. Grant the IIS application-pool identity access to that directory, restrict other access, and back it up. Keys are protected with Windows DPAPI for the local machine. Use HTTPS for the dashboard and restrict network access appropriately even with authentication enabled.

```json
{
  "SentinelMode": true,
  "SendTimeout": 60,
  "ReceiveTimeout": 60,
  "BufferSize": 4096,
  "LogLevel": "Info",
  "DatabasePath": "stats.db",
  "DashboardUrl": "https://proxy.neilcaruana.com/hubs/proxy-events",
  "ProxyEventsPublisherKey": "",
  "AbuseIPDBApiKey": "YOUR_API_KEY",
  "EndPoints": [
    {
      "ProxyType": "Forward",
      "ListeningAddress": "192.168.1.100",
      "ListeningPortRange": "80",
      "TargetHost": "localhost",
      "TargetPort": 81
    },
    {
      "ProxyType": "Forward",
      "ListeningAddress": "192.168.1.100",
      "ListeningPortRange": "443",
      "TargetHost": "localhost",
      "TargetPort": 444
    },
    {
      "ProxyType": "Honeypot",
      "ListeningAddress": "192.168.1.100",
      "ListeningPortRange": "1-79"
    },
    {
      "ProxyType": "Honeypot",
      "ListeningAddress": "192.168.1.100",
      "ListeningPortRange": "82-442"
    }
  ]
}
```