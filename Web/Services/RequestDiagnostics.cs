using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Web.Controllers;

namespace Web.Services;

internal sealed class RequestDiagnostics(RequestDelegate next, ILogger<RequestDiagnostics> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var start = Stopwatch.GetTimestamp();
        var status = StatusCodes.Status500InternalServerError;
        try
        {
            await next(context);
            status = context.Response.StatusCode;
        }
        finally
        {
            var endpoint = context.Features.Get<IExceptionHandlerFeature>()?.Endpoint ?? context.GetEndpoint();
            var actionName = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>()?.ActionName;
            var level = status >= StatusCodes.Status500InternalServerError ? LogLevel.Error : LogLevel.Information;
            logger.Log(level, "HTTP {Method} {RouteCategory} responded {StatusCode} in {ElapsedMs:F2} ms. Request {RequestId}",
                context.Request.Method, RouteCategory(actionName), status, Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                RequestId(context));
        }
    }

    internal static string RequestId(HttpContext context) => Activity.Current?.Id ?? context.TraceIdentifier;

    internal static string RouteCategory(string? actionName) => actionName switch
    {
        nameof(HomeController.Index) or nameof(HomeController.City) => "timetable",
        nameof(HomeController.Today) => "today",
        nameof(HomeController.Export) => "calendar-export",
        nameof(HomeController.Offline) or nameof(HomeController.OfflinePlan) => "offline",
        nameof(HomeController.Places) or nameof(HomeController.PlaceSuggestions) => "place-search",
        nameof(HomeController.Settings) => "settings",
        nameof(HomeController.Language) or nameof(HomeController.Angles) or nameof(HomeController.Asr)
            or nameof(HomeController.Statistics) => "preference",
        nameof(HomeController.Method) or nameof(HomeController.Privacy) or nameof(HomeController.Correction) => "information",
        _ => "other"
    };
}
