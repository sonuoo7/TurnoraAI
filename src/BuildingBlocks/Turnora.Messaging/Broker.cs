using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;

namespace Turnora.Messaging;

public sealed class BrokerSettings
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public bool Tls { get; set; }
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string Exchange { get; set; } = "turnora.events";
    public string RoutingKey { get; set; } = "queue.visit.changed.v1";
    public string Queue { get; set; } = "notification.visit.v1";
    public int PollMilliseconds { get; set; } = 500;
    public int BatchSize { get; set; } = 32;
    public static BrokerSettings From(IConfiguration config)
    {
        var s = config.GetSection("RabbitMQ").Get<BrokerSettings>() ?? new();
        if (s.Enabled && (string.IsNullOrWhiteSpace(s.User) || string.IsNullOrWhiteSpace(s.Password) ||
            s.Port is < 1 or > 65535 || s.PollMilliseconds is < 50 or > 60000 || s.BatchSize is < 1 or > 256 ||
            new[] { s.Host, s.Exchange, s.Queue, s.RoutingKey }.Any(string.IsNullOrWhiteSpace)))
            throw new InvalidOperationException("Invalid RabbitMQ configuration.");
        return s;
    }
}

public interface IConfirmedPublisher
{
    Task Send(string exchange, string key, ReadOnlyMemory<byte> body, string id, IDictionary<string,object?> headers, CancellationToken ct);
}

public sealed class BrokerSession(IConnection connection, IChannel channel) : IAsyncDisposable, IConfirmedPublisher
{
    public IChannel Channel => channel;
    public static readonly int[] RetrySeconds = [1, 5, 30];
    public static async Task<BrokerSession> Connect(BrokerSettings s, string name, CancellationToken ct)
    {
        var factory = new ConnectionFactory { HostName = s.Host, Port = s.Port, VirtualHost = s.VirtualHost,
            UserName = s.User, Password = s.Password, AutomaticRecoveryEnabled = false,
            Ssl = new SslOption { Enabled = s.Tls, ServerName = s.Host }, RequestedConnectionTimeout = TimeSpan.FromSeconds(4) };
        var connection = await factory.CreateConnectionAsync(name, ct);
        try
        {
            var ch = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
            await ch.ExchangeDeclareAsync(s.Exchange, ExchangeType.Topic, durable:true, autoDelete:false, cancellationToken:ct);
            var quorum = new Dictionary<string,object?> { ["x-queue-type"] = "quorum" };
            // Application retries are bounded separately. Losing the redirect route must never
            // discard an unacknowledged original at the quorum delivery limit.
            var intake = new Dictionary<string,object?>(quorum) { ["x-delivery-limit"] = -1 };
            await ch.QueueDeclareAsync(s.Queue, true, false, false, intake, cancellationToken:ct);
            await ch.QueueBindAsync(s.Queue, s.Exchange, s.RoutingKey, cancellationToken:ct);
            await ch.QueueDeclareAsync(s.Queue + ".parked", true, false, false, quorum, cancellationToken:ct);
            foreach (var delay in RetrySeconds)
            {
                var args = new Dictionary<string,object?>(quorum) { ["x-message-ttl"] = 1000 * delay,
                    ["x-dead-letter-exchange"] = "", ["x-dead-letter-routing-key"] = s.Queue,
                    ["x-overflow"] = "reject-publish", ["x-dead-letter-strategy"] = "at-least-once" };
                await ch.QueueDeclareAsync(s.Queue + ".retry." + delay, true, false, false, args, cancellationToken:ct);
            }
            return new(connection,ch);
        }
        catch { await connection.DisposeAsync(); throw; }
    }
    public async Task Send(string exchange, string key, ReadOnlyMemory<byte> body, string id, IDictionary<string,object?> headers, CancellationToken ct)
    {
        var properties = new BasicProperties { Persistent = true, ContentType = "application/json", MessageId = id,
            CorrelationId = id, Headers = headers };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        await channel.BasicPublishAsync(exchange, key, mandatory:true, properties, body, deadline.Token);
    }
    public async ValueTask DisposeAsync()
    {
        try { await channel.DisposeAsync(); } finally { await connection.DisposeAsync(); }
    }
}
