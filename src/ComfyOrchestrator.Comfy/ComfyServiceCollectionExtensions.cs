using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Comfy;

public static class ComfyServiceCollectionExtensions
{
    public static IServiceCollection AddComfyClient(this IServiceCollection services)
    {
        services.AddHttpClient(HttpComfyUiClient.IdempotentClientName)
            .AddStandardResilienceHandler(opts =>
            {
                opts.AttemptTimeout.Timeout = TimeSpan.FromSeconds(4);
                opts.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);
                opts.Retry.MaxRetryAttempts = 2;
                opts.Retry.Delay = TimeSpan.FromMilliseconds(250);
                opts.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10);
            });

        services.AddHttpClient(HttpComfyUiClient.NonIdempotentClientName);

        services.AddSingleton<HttpComfyUiClient>();
        services.AddSingleton<InMemoryFakeComfyUiClient>();
        services.AddSingleton<IComfyUiClient>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<ComfyUiOptions>>().Value;
            return opts.Provider.Equals("InMemoryFake", StringComparison.OrdinalIgnoreCase)
                ? sp.GetRequiredService<InMemoryFakeComfyUiClient>()
                : sp.GetRequiredService<HttpComfyUiClient>();
        });

        return services;
    }
}
