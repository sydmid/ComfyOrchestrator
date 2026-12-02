using ComfyOrchestrator.Api.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Infrastructure.Security;

public sealed class ApiKeyMiddleware(RequestDelegate next, IOptionsMonitor<SecurityOptions> securityOptions)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var expected = securityOptions.CurrentValue.ApiKey;
        if (string.IsNullOrWhiteSpace(expected))
        {
            await next(context);
            return;
        }

        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api") && !path.StartsWithSegments("/hubs"))
        {
            await next(context);
            return;
        }

        if (path.Equals("/api/healthz", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var provided = context.Request.Headers["X-Api-Key"].FirstOrDefault();
        if (string.IsNullOrEmpty(provided) && path.StartsWithSegments("/hubs"))
            provided = context.Request.Query["access_token"].FirstOrDefault();

        if (!string.Equals(provided, expected, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Invalid or missing API key." });
            return;
        }

        await next(context);
    }
}
