using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Prometheus;

namespace PokerPlatform.Infrastructure;

public static class ObservabilityExtensions
{
    public static IServiceCollection AddPokerObservability(
        this IServiceCollection services,
        string serviceName,
        string otlpEndpoint = "http://localhost:4317")
    {
        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(t => t
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint)))
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation());

        return services;
    }

    public static IApplicationBuilder UsePokerObservability(this IApplicationBuilder app)
    {
        app.UseMetricServer();   // /metrics endpoint for Prometheus scrape (prometheus-net)
        return app;
    }
}
