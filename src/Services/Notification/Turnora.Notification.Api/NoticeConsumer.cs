using Turnora.Observability;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using Turnora.Contracts;
using Turnora.Messaging;

namespace Turnora.Notification.Api;

public sealed class NoticeConsumer(BrokerSettings settings, BrokerStatus status, IServiceScopeFactory scopes,
    FlowHints hints, ILogger<NoticeConsumer> log) : BrokerWorker(settings, status, log)
{
    private long nextSample;
    private static readonly System.Diagnostics.Metrics.Gauge<long> Parked =
        Telemetry.Metrics.CreateGauge<long>("turnora.messaging.parked.depth", "{message}");

    protected override async Task<int> Drain(BrokerSession session, CancellationToken ct)
    {
        if (Environment.TickCount64 >= nextSample)
        {
            Parked.Record(await session.Channel.MessageCountAsync(Settings.Queue + ".parked", ct));
            nextSample = Environment.TickCount64 + 5000;
        }
        for (var i = 0; i < Settings.BatchSize; i++)
        {
            var delivery = await session.Channel.BasicGetAsync(Settings.Queue, false, ct);
            if (delivery == null) return i;
            await Handle(session, delivery.Body, delivery.BasicProperties.MessageId, delivery.BasicProperties.Headers, ct);
            await session.Channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
        }
        return Settings.BatchSize;
    }

    public async Task Handle(IConfirmedPublisher publisher, ReadOnlyMemory<byte> body, string? id,
        IDictionary<string,object?>? headers, CancellationToken ct)
    {
        var attempt = headers?.TryGetValue("attempt", out var number) == true && number is int count && count >= 0 ? count : 0;
        var started = Stopwatch.GetTimestamp();
        var parent = headers?.TryGetValue("traceparent",out var field) == true && field is byte[] value && value.Length == 55
            ? Encoding.ASCII.GetString(value) : null;
        using var activity = Telemetry.Message("notification.consume",ActivityKind.Consumer,parent,Settings.Queue);
        var trace = new Dictionary<string,object?>();
        if (activity?.Id != null) trace["traceparent"] = activity.Id;
        else if (ActivityContext.TryParse(parent,null,out _)) trace["traceparent"] = parent;

        async Task Redirect(string reason, bool transient)
        {
            var retry = transient && attempt < BrokerSession.RetrySeconds.Length;
            var target = Settings.Queue + (retry ? ".retry." + BrokerSession.RetrySeconds[attempt] : ".parked");
            activity?.SetStatus(ActivityStatusCode.Error);
            activity?.SetTag("turnora.outcome", reason);
            if (retry) Telemetry.Retries.Add(1, new KeyValuePair<string,object?>("stage","consume"));
            trace["attempt"] = retry ? attempt + 1 : attempt;
            trace["reason"] = reason;
            var messageId = Guid.TryParse(id, out var parsed) ? parsed.ToString() : "invalid";
            await publisher.Send("", target, body, messageId, trace, ct);
            log.LogWarning("Delivery {Operation} returned {Outcome} on attempt {Attempt}", "redirect",reason,attempt);
        }

        VisitChanged change;
        try { change = VisitChanged.Parse(body.Span, id); }
        catch (Exception e) when (e is InvalidDataException or JsonException or FormatException)
        {
            await Redirect("invalid_event", false);
            return;
        }
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (!await scope.ServiceProvider.GetRequiredService<NoticeDb>().Record(change,ct)) return;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await Redirect("store_failure", true);
            return;
        }
        Telemetry.Processing.Record(Stopwatch.GetElapsedTime(started).TotalSeconds,new KeyValuePair<string,object?>("stage","consume"));
        log.LogInformation("Committed {Operation} for visit version {Version}", "notification.consume", change.AggregateVersion);
        try { await hints.Send(change, ct); }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("Live refresh unavailable for {Operation}", "notification.consume");
        }
    }
}
