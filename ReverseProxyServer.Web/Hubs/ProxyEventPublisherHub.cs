using Kavalan.Logging;
using Microsoft.AspNetCore.SignalR;
using ReverseProxyServer.Web.Services;

namespace ReverseProxyServer.Web.Hubs;

public sealed class ProxyEventPublisherHub(IHubContext<ProxyEventHub> viewers, ProxyEventRelay relay) : Hub
{
    public async Task LogEvent(LogEvent logEvent)
    {
        await viewers.Clients.All.SendAsync("ReceiveLogEvent", logEvent);
        await relay.PublishAsync(logEvent);
    }
}
