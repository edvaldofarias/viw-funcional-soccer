using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Viw.WebApi.Observability;

/// <summary>Exporta logs, traces e métricas da API por OTLP quando um endpoint estiver configurado.</summary>
public static class TelemetrySetup
{
    /// <summary>Nome do serviço exibido no Grafana.</summary>
    public const string ServiceName = "viw-api";

    /// <summary>
    /// Ativa o OpenTelemetry somente se <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> existir.
    /// Endpoint, cabeçalhos e protocolo seguem as variáveis padrão <c>OTEL_EXPORTER_OTLP_*</c>.
    /// </summary>
    public static WebApplicationBuilder AddViwTelemetry(this WebApplicationBuilder builder)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"])) return builder;

        builder.Logging.AddOpenTelemetry(options =>
        {
            options.IncludeFormattedMessage = true;
            options.IncludeScopes = true;
        });
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(ServiceName, serviceVersion: typeof(TelemetrySetup).Assembly.GetName().Version?.ToString())
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName.ToLowerInvariant())]))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options =>
                {
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health");
                    options.RecordException = true;
                })
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation(options => options.RecordException = true))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation()
                .AddRuntimeInstrumentation())
            .UseOtlpExporter();
        return builder;
    }
}
