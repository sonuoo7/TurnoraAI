using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Turnora.Observability;

public static class Telemetry
{
    public const string Name = "Turnora";
    public static readonly ActivitySource Spans = new(Name);
    public static readonly Meter Metrics = new(Name);
    internal static readonly Histogram<double> Latency = Metrics.CreateHistogram<double>("turnora.request.duration", "s");
    public static readonly Counter<long> Conflicts = Metrics.CreateCounter<long>("turnora.dispatch.conflicts");
    public static readonly Counter<long> Retries = Metrics.CreateCounter<long>("turnora.messaging.retries");
    public static readonly Histogram<double> Processing = Metrics.CreateHistogram<double>("turnora.messaging.duration", "s");

    public static void ConfigureTelemetry(this WebApplicationBuilder builder, string service)
    {
        var endpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        var sdk = builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(service,autoGenerateServiceInstanceId:false));
        sdk.WithTracing(t => {
            t.AddSource(Name)
                .AddAspNetCoreInstrumentation(o => o.Filter = c => !c.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation()
                .AddProcessor(new SafeSpans());
            if (!string.IsNullOrWhiteSpace(endpoint))
                t.AddOtlpExporter(o => Export(o, endpoint, "traces"));
        });
        sdk.WithMetrics(m => {
            m.AddMeter(Name);
            if (!string.IsNullOrWhiteSpace(endpoint))
                m.AddOtlpExporter(o => Export(o, endpoint, "metrics"));
        });
    }

    private static void Export(OtlpExporterOptions options, string address, string signal)
    {
        options.Protocol = OtlpExportProtocol.HttpProtobuf;
        options.Endpoint = new Uri(address.TrimEnd('/') + "/v1/" + signal);
        options.TimeoutMilliseconds = 2000;
    }

    // Keep bounded, application-defined dimensions. In particular no url.full, query
    // strings, customer identifiers, SQL, JWTs, request bodies or exception text.
    private sealed class SafeSpans : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity span)
        {
            foreach (var tag in span.TagObjects.ToArray())
                if (tag.Key is not ("http.request.method" or "http.response.status_code" or "http.route"
                    or "db.system.name" or "messaging.system" or "messaging.operation.name"
                    or "messaging.destination.name" or "turnora.command" or "turnora.outcome"))
                    span.SetTag(tag.Key,null);
            if (span.Kind == ActivityKind.Client && span.Source.Name.StartsWith("System.Net.Http"))
                span.DisplayName = "HTTP " + span.GetTagItem("http.request.method");
            if (span.Kind == ActivityKind.Server)
                span.DisplayName = "HTTP " + span.GetTagItem("http.request.method") + " " + span.GetTagItem("http.route");
        }
    }

    public static Activity? Message(string operation, ActivityKind kind, string? parent, string destination)
    {
        ActivityContext.TryParse(parent, null, isRemote:true, out var context);
        var span = Spans.StartActivity(operation, kind, context);
        span?.SetTag("messaging.system", "rabbitmq");
        span?.SetTag("messaging.operation.name", operation);
        span?.SetTag("messaging.destination.name", destination);
        return span;
    }
}
