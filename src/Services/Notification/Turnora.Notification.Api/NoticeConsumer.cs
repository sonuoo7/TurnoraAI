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
    protected override async Task<int> Drain(BrokerSession session, CancellationToken ct)
    {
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
        var trace = new Dictionary<string,object?>();
        foreach (var name in new[] { "traceparent", "tracestate" })
            if (headers?.TryGetValue(name, out var field) == true && field is byte[] value && value.Length <= 512)
                trace[name] = Encoding.UTF8.GetString(value);
        using var activity = new Activity("notification.consume");
        if (trace.TryGetValue("traceparent", out var parent) && ActivityContext.TryParse((string?)parent,
            trace.GetValueOrDefault("tracestate") as string, out var context))
            activity.SetParentId(context.TraceId, context.SpanId, context.TraceFlags);
        activity.Start();

        async Task Redirect(string reason, bool transient)
        {
            var retry = transient && attempt < BrokerSession.RetrySeconds.Length;
            var target = Settings.Queue + (retry ? ".retry." + BrokerSession.RetrySeconds[attempt] : ".parked");
            trace["attempt"] = retry ? attempt + 1 : attempt;
            trace["reason"] = reason;
            var messageId = Guid.TryParse(id, out var parsed) ? parsed.ToString() : "invalid";
            await publisher.Send("", target, body, messageId, trace, ct);
            log.LogWarning("Redirected {EventId} to {Destination} for {Reason}", messageId, target, reason);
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
        log.LogInformation("Committed visit notice {EventId}", change.EventId);
        try { await hints.Send(change, ct); }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("Live refresh unavailable for {EventId}", change.EventId);
        }
    }
}
