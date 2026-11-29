using Serilog.Core;
using Serilog.Events;

namespace Web.Services;

internal sealed class RequestLogPrivacy : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        // ASP.NET Core adds this scope property even when hosting diagnostics are suppressed.
        logEvent.RemovePropertyIfPresent("RequestPath");
    }
}
