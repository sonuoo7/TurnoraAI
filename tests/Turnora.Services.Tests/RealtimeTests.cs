using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using Turnora.Observability;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using Turnora.Contracts;
using Turnora.Messaging;
using Turnora.Notification.Api;
using Turnora.Queue.Api;
using Turnora.Queue.Infrastructure;
using Xunit;

namespace Turnora.Services.Tests;

public sealed class RealtimeTests : IAsyncLifetime
{
    private readonly string directory = Directory.CreateTempSubdirectory("turnora-flow-").FullName;
    private readonly BrokerSettings settings = new() { Queue = "test." + Guid.NewGuid().ToString("N") };
    private readonly VisitChanged change = new(Guid.NewGuid(), "VisitChanged", 1, Guid.NewGuid(), Guid.NewGuid(),
        1, DateTimeOffset.UtcNow, new(Guid.NewGuid(), null, "Booked", "booked"));
    private ServiceProvider provider = null!;
    private NoticeDb Notices => provider.GetRequiredService<NoticeDb>();
    private QueueDb Queue => provider.GetRequiredService<QueueDb>();
    private OutboxPublisher Publisher => new(settings, new(settings), provider.GetRequiredService<IServiceScopeFactory>(),
        NullLogger<OutboxPublisher>.Instance);

    public async Task InitializeAsync()
    {
        string Store(string name) => $"Data Source={Path.Combine(directory, name + ".db")};Pooling=False";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddSingleton<FlowHints>();
        services.AddDbContext<NoticeDb>(o => o.UseSqlite(Store("notifications")));
        services.AddDbContext<QueueDb>(o => o.UseSqlite(Store("queue")));
        provider = services.BuildServiceProvider();
        await Notices.Database.MigrateAsync();
        await Queue.Database.MigrateAsync();
        Queue.Counters.Add(new() { BusinessId = change.BusinessId });
        Queue.Visits.Add(new() { BusinessId = change.BusinessId, VisitId = change.AggregateId, CustomerId = change.Data.CustomerId,
            OfferingId = Guid.NewGuid(), SnapshotJson = "{}", State = "Booked", Version = 1, ReservedStartUtc = 1, ReservedEndUtc = 2 });
        Queue.Outbox.Add(new() { EventId = change.EventId, BusinessId = change.BusinessId, VisitId = change.AggregateId,
            Version = 1, Body = JsonSerializer.Serialize(change, JsonSerializerOptions.Web) });
        await Queue.SaveChangesAsync();
        Queue.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        await provider.DisposeAsync();
        Directory.Delete(directory, true);
    }

    private sealed class Transport : IConfirmedPublisher
    {
        public readonly List<string> Ids = [];
        public bool Fail = true;
        public string? LastRoute { get; private set; }
        public Task Send(string exchange, string key, ReadOnlyMemory<byte> body, string id,
            IDictionary<string,object?> headers, CancellationToken ct)
        {
            LastRoute = key;
            Ids.Add(id);
            if (Fail) throw new IOException();
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task LostConfirmKeepsTheSameIdAndBacksOff()
    {
        using var listener = new MeterListener();
        long retries = 0;
        listener.InstrumentPublished = (instrument, subscriber) =>
        {
            if (instrument == Telemetry.Retries) subscriber.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, count, tags, _) =>
        {
            foreach (var tag in tags)
                if (tag is { Key: "stage", Value: "publish" }) Interlocked.Add(ref retries, count);
        });
        listener.Start();
        var sender = new Transport();
        await Assert.ThrowsAsync<IOException>(() => Publisher.PublishDue(sender,default));
        var row = await Queue.Outbox.AsNoTracking().SingleAsync();
        Assert.Null(row.PublishedAt);
        Assert.Equal(1,row.Attempts);
        Assert.True(row.NextAttemptAt > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        await Queue.Outbox.ExecuteUpdateAsync(x => x.SetProperty(r => r.NextAttemptAt,0L));
        sender.Fail = false;
        await Publisher.PublishDue(sender,default);
        Assert.Equal(1, retries);
        Assert.Equal(new[] { change.EventId.ToString(), change.EventId.ToString() }, sender.Ids);
        Assert.NotNull((await Queue.Outbox.SingleAsync()).PublishedAt);
        Assert.Equal(0, await Publisher.PublishDue(sender,default));
    }

    [Fact]
    public async Task ActiveLeaseIsSkippedAndAbandonedLeaseRecovers()
    {
        var sender = new Transport { Fail = false };
        var future = DateTimeOffset.UtcNow.AddSeconds(30).ToUnixTimeMilliseconds();
        await Queue.Outbox.ExecuteUpdateAsync(u => u.SetProperty(x => x.NextAttemptAt, future));
        Assert.Equal(0, await Publisher.PublishDue(sender,default));
        await Queue.Outbox.ExecuteUpdateAsync(u => u.SetProperty(x => x.NextAttemptAt, 0L));
        await Task.WhenAll(Publisher.PublishDue(sender,default),Publisher.PublishDue(sender,default));
        Assert.Single(sender.Ids);
    }

    [Fact]
    public async Task AtomicInboxRollbackAndDuplicateAfterReopen()
    {
        await Notices.Database.ExecuteSqlRawAsync("CREATE TRIGGER deny_notice BEFORE INSERT ON Notices BEGIN SELECT RAISE(ABORT,'test'); END;");
        await Assert.ThrowsAsync<DbUpdateException>(() => Notices.Record(change,default));
        Notices.ChangeTracker.Clear();
        Assert.Empty(await Notices.Inbox.ToListAsync());
        await Notices.Database.ExecuteSqlRawAsync("DROP TRIGGER deny_notice");
        Assert.True(await Notices.Record(change,default));
        using var scope = provider.CreateScope();
        var reopened = scope.ServiceProvider.GetRequiredService<NoticeDb>();
        Assert.False(await reopened.Record(change,default));
        Assert.Single(await reopened.Inbox.ToListAsync());
        Assert.Single(await reopened.Notices.ToListAsync());
    }

    [Fact]
    public async Task OutOfOrderVisitsAreImmutableAndCursorsCannotCrossBoundaries()
    {
        var next = change with { EventId = Guid.NewGuid(), AggregateVersion = 2,
            Data = new(change.Data.CustomerId,"Booked","Waiting","checkedIn") };
        foreach (var item in new[] { next, change, change with { EventId = Guid.NewGuid(), BusinessId = Guid.NewGuid() },
            change with { EventId = Guid.NewGuid(), Data = change.Data with { CustomerId = Guid.NewGuid() } } })
            Assert.True(await Notices.Record(item,default));
        var query = new NoticeQuery(Notices,new EphemeralDataProtectionProvider());
        var tenant = change.BusinessId;
        var subject = change.Data.CustomerId;
        var first = await query.List(tenant,subject,1,null,default);
        Assert.NotNull(first.NextCursor);
        var last = await query.List(tenant,subject,1,first.NextCursor,default);
        Assert.Null(last.NextCursor);
        Assert.Equal(new[] { 1, 2 }, first.Items.Concat(last.Items).Select(x => x.VisitVersion).Order().ToArray());
        await Assert.ThrowsAnyAsync<CryptographicException>(() => query.List(Guid.NewGuid(),subject,1,first.NextCursor,default));
        await Assert.ThrowsAnyAsync<CryptographicException>(() => query.List(tenant,Guid.NewGuid(),1,first.NextCursor,default));
    }

    [Fact]
    public void RejectsWrongIdUnknownVersionAndInvalidState()
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(change, JsonSerializerOptions.Web);
        Assert.Equal(change, VisitChanged.Parse(body,change.EventId.ToString()));
        Assert.Throws<InvalidDataException>(() => VisitChanged.Parse(body,Guid.NewGuid().ToString()));
        foreach (var invalid in new[] { change with { SchemaVersion = 2 }, change with { BusinessId = Guid.Empty },
            change with { Data = change.Data with { State = "Completed" } } })
            Assert.Throws<InvalidDataException>(() => VisitChanged.Parse(JsonSerializer.SerializeToUtf8Bytes(invalid,JsonSerializerOptions.Web),invalid.EventId.ToString()));
    }

    [Fact]
    public async Task ExhaustionParksAndAnUnconfirmedRedirectFailsTheDelivery()
    {
        var consumer = new NoticeConsumer(settings, new(settings), provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<FlowHints>(), NullLogger<NoticeConsumer>.Instance);
        await Notices.Database.ExecuteSqlRawAsync("CREATE TRIGGER offline BEFORE INSERT ON Notices BEGIN SELECT RAISE(ABORT,'test'); END;");
        var body = JsonSerializer.SerializeToUtf8Bytes(change,JsonSerializerOptions.Web);
        var sender = new Transport { Fail = false };
        for (var i = 0; i <= BrokerSession.RetrySeconds.Length; i++)
        {
            await consumer.Handle(sender,body,change.EventId.ToString(),new Dictionary<string,object?> { ["attempt"] = i },default);
            Assert.Equal(settings.Queue + (i == BrokerSession.RetrySeconds.Length ? ".parked" : ".retry." + BrokerSession.RetrySeconds[i]),sender.LastRoute);
        }
        sender.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => consumer.Handle(sender,body,change.EventId.ToString(),null,default));
        Assert.Empty(await Notices.Inbox.ToListAsync());
        Assert.Empty(await Notices.Notices.ToListAsync());
    }

    private sealed class BrokerFact : FactAttribute
    {
        public BrokerFact()
        {
            if (Environment.GetEnvironmentVariable("TURNORA_TEST_PORT") == null) Skip = "Configure a disposable RabbitMQ test instance.";
        }
    }

    [BrokerFact]
    public async Task RealQuorumDeliveryRetryParkingAndRedelivery()
    {
        settings.Host = "127.0.0.1";
        settings.Port = int.Parse(Environment.GetEnvironmentVariable("TURNORA_TEST_PORT")!);
        settings.User = Environment.GetEnvironmentVariable("TURNORA_TEST_USER")!;
        settings.Password = Environment.GetEnvironmentVariable("TURNORA_TEST_PASSWORD")!;
        settings.Exchange = settings.Queue + ".events";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = timeout.Token;
        await using var session = await BrokerSession.Connect(settings,"turnora-test",ct);
        var ch = session.Channel;
        var consumer = new NoticeConsumer(settings, new(settings), provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<FlowHints>(), NullLogger<NoticeConsumer>.Instance);
        async Task<BasicGetResult> Receive(string queue)
        {
            while (true)
            {
                var delivery = await ch.BasicGetAsync(queue,false,ct);
                if (delivery != null) return delivery;
                await Task.Delay(100,ct);
            }
        }
        async Task Process(BasicGetResult delivery)
        {
            await consumer.Handle(session, delivery.Body, delivery.BasicProperties.MessageId, delivery.BasicProperties.Headers, ct);
            await ch.BasicAckAsync(delivery.DeliveryTag,false,ct);
        }
        await Publisher.PublishDue(session,ct);
        var first = await Receive(settings.Queue);
        Assert.True(first.BasicProperties.Persistent);
        await Notices.Database.ExecuteSqlRawAsync("CREATE TRIGGER busy BEFORE INSERT ON Notices BEGIN SELECT RAISE(ABORT,'test'); END;",ct);
        await Process(first);
        Assert.Empty(await Notices.Inbox.ToListAsync(ct));
        await Notices.Database.ExecuteSqlRawAsync("DROP TRIGGER busy",ct);
        var retry = await Receive(settings.Queue);
        Assert.Equal(1,retry.BasicProperties.Headers!["attempt"]);
        // Commit and lose the ack. A real redelivery and an independent publisher
        // replay both exercise the persisted inbox after the store recovers.
        await consumer.Handle(session, retry.Body, retry.BasicProperties.MessageId, retry.BasicProperties.Headers, ct);
        await ch.BasicNackAsync(retry.DeliveryTag, false, true, ct);
        var redelivery = await Receive(settings.Queue);
        Assert.True(redelivery.Redelivered);
        await Process(redelivery);
        await session.Send(settings.Exchange,settings.RoutingKey,retry.Body,change.EventId.ToString(),new Dictionary<string,object?>(),ct);
        await Process(await Receive(settings.Queue));
        Assert.Single(await Notices.Notices.ToListAsync(ct));
        Assert.Single(await Notices.Inbox.ToListAsync(ct));
        await session.Send(settings.Exchange,settings.RoutingKey,"{}"u8.ToArray(),Guid.NewGuid().ToString(),new Dictionary<string,object?>(),ct);
        await Process(await Receive(settings.Queue));
        var parked = await Receive(settings.Queue + ".parked");
        Assert.Equal("invalid_event",Encoding.UTF8.GetString((byte[])parked.BasicProperties.Headers!["reason"]!));
        await ch.BasicAckAsync(parked.DeliveryTag,false,ct);
        await Assert.ThrowsAsync<RabbitMQ.Client.Exceptions.PublishReturnException>(() =>
            session.Send(settings.Exchange,"unbound",first.Body,change.EventId.ToString(),new Dictionary<string,object?>(),ct));
    }
}
