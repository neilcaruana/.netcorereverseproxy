using Kavalan.Logging;

namespace ReverseProxyServer.Web.Services;

public sealed class ProxyEventRelay(ILogger<ProxyEventRelay> logger)
{
    public event Func<LogEvent, Task>? EventReceived;

    public async Task PublishAsync(LogEvent logEvent)
    {
        var handlers = EventReceived;
        if (handlers is null) return;

        foreach (Func<LogEvent, Task> handler in handlers.GetInvocationList())
        {
            try { await handler(logEvent); }
            catch (Exception exception) { logger.LogError(exception, "Failed to deliver a live event to a legacy dashboard session."); }
        }
    }
}
