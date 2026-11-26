using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace StockFlow.ServiceDefaults;

/// <summary>
/// Supervision commune aux services, sur le modèle des « ServiceDefaults » de .NET Aspire :
/// <list type="bullet">
/// <item>traces distribuées OpenTelemetry (HTTP entrant/sortant, PostgreSQL, RabbitMQ via MassTransit, code métier)
/// exportées en OTLP vers Jaeger : une commande se suit de l'API jusqu'à NotifyHub ;</item>
/// <item>métriques (HTTP, runtime .NET, MassTransit, compteurs métier) exposées sur <c>/metrics</c> pour Prometheus ;</item>
/// <item>identifiants de trace dans les journaux, pour passer d'une ligne de log à la trace complète.</item>
/// </list>
/// </summary>
public static class ObservabilityExtensions
{
    /// <param name="sources">Sources d'activités et compteurs propres au service (ex. « StockFlow », « NotifyHub »).</param>
    public static IHostApplicationBuilder AddObservability(this IHostApplicationBuilder builder, string serviceName, params string[] sources)
    {
        // Sources émises nativement par les bibliothèques : Npgsql (requêtes SQL) et MassTransit (publication / consommation).
        string[] activitySources = ["Npgsql", "MassTransit", .. sources];
        string[] meters = ["MassTransit", .. sources];

        builder.Logging.Configure(o => o.ActivityTrackingOptions =
            ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId | ActivityTrackingOptions.ParentId);
        builder.Logging.AddSimpleConsole(o =>
        {
            o.IncludeScopes = true; // affiche TraceId / SpanId avec chaque message
            o.SingleLine = true;
            o.TimestampFormat = "HH:mm:ss ";
        });

        var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName, serviceVersion: typeof(ObservabilityExtensions).Assembly.GetName().Version?.ToString()))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(o => o.Filter = context => !IsInfrastructureEndpoint(context.Request.Path))
                    .AddHttpClientInstrumentation()
                    .AddSource(activitySources);

                // Sans collecteur configuré (tests, développement), les traces ne sont pas exportées.
                if (!string.IsNullOrWhiteSpace(otlpEndpoint)) tracing.AddOtlpExporter();
            })
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(meters)
                .AddPrometheusExporter());

        return builder;
    }

    /// <summary>Expose <c>/metrics</c> au format Prometheus. En production, à réserver au réseau interne.</summary>
    public static WebApplication MapObservabilityEndpoints(this WebApplication app)
    {
        app.MapPrometheusScrapingEndpoint();
        return app;
    }

    // Les sondes de santé et la collecte Prometheus ne sont pas tracées : elles noieraient les vraies requêtes.
    private static bool IsInfrastructureEndpoint(PathString path)
        => path.StartsWithSegments("/metrics") || path.StartsWithSegments("/health");
}
