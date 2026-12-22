# .NET Core Reverse Proxy
A high-performance TCP reverse proxy and honeypot built in C# on .NET 11. Designed for both traffic forwarding and honeypot monitoring, it captures and logs all connection activity in real-time to a local SQLite database.

## Features
* **Forward Proxy** — Relays TCP traffic to configured target hosts with full request/response capture
* **Honeypot Mode** — Listens on configurable port ranges, captures attacker payloads, and drops connections
* **Sentinel Mode** — Automatically listens on all 65,000 ports for maximum security coverage
* **AbuseIPDB Integration** — Cross-references connecting IPs against the AbuseIPDB threat database and auto-blacklists threats
* **Real-time Dashboard** — Blazor Server UI with SignalR-powered live event streaming and world heatmap
* **SQLite Storage** — All connections, IP history, and abuse data persisted locally
* **Composite Logging** — Console, file, and SignalR logger outputs running simultaneously
* **Async I/O** — Leverages async/await and System.IO.Pipelines for efficient network operations
* **Duplex Streaming** — Real-time bidirectional data capture with interception and logging
* **Cancellation Support** — Graceful shutdown with proper cleanup

## Configuration
Listening endpoints are configured through `appsettings.json`. Each entry in the `EndPoints` section defines a proxy endpoint with its own type, listening port ranges, target host, and target port.

The `DashboardUrl` setting points to the Blazor Server dashboard's SignalR hub for real-time event streaming.

### Dashboard hosting

The web dashboard does not hard-code a production address: when published to IIS, configure its IP address, port and host name in the IIS site bindings. Install the matching .NET Hosting Bundle and use an application pool with no managed code. A binding cannot share an IP and port already held by the proxy; for example, IIS can listen on ports 81 and 444 while the proxy listens on ports 80 and 443. Configure an HTTPS IIS binding with a certificate for the dashboard hostname. The TCP proxy forwards traffic to its configured target, where IIS selects a site by host name. Production HTTP requests redirect to HTTPS on public port 443; the development profiles remain HTTP.

To redirect at IIS before the application handles requests, add a site-level URL Rewrite rule matching HTTP requests and redirecting to the public HTTPS hostname on port 443, preserving the path and query string. Keep IIS's Require SSL option disabled on the HTTP binding so the redirect can run instead of returning HTTP 403.

Configure the console's `DashboardUrl` to a trusted HTTPS URL that reaches the IIS dashboard's SignalR hub, including the host name and port required by its binding (for example, `https://proxy.example.com:444/hubs/proxy-events` when connecting directly to IIS, or `https://proxy.example.com/hubs/proxy-events` through the proxy). Ensure that name resolves to the server from the console process and that its certificate is trusted. For development, use the matching local HTTP profile URL. Set the dashboard's `Database:Path` to the proxy database and grant the IIS application pool identity the necessary access to it and its directory.

In Visual Studio, start `ReverseProxyServer.Web` using the `http` profile for Kestrel on `localhost:5100`, or `IIS Express` on `localhost:5101`. These development-only launch settings do not control published IIS bindings. Adjust the console's `DashboardUrl` to match whichever dashboard instance should receive events.

The dashboard has no built-in authentication. Restrict its IIS binding and network access, or add appropriate authentication and HTTPS before exposing it beyond a trusted local environment.

```json
{
  "SentinelMode": true,
  "SendTimeout": 60,
  "ReceiveTimeout": 60,
  "BufferSize": 4096,
  "LogLevel": "Info",
  "DatabasePath": "stats.db",
  "DashboardUrl": "http://ADDRESS:PORT/hubs/proxy-events",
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
      "ListeningPortRange": "1-79",
      "TargetHost": "localhost",
      "TargetPort": -1
    },
    {
      "ProxyType": "Honeypot",
      "ListeningAddress": "192.168.1.100",
      "ListeningPortRange": "82-442",
      "TargetHost": "localhost",
      "TargetPort": -1
    }
  ]
}
```