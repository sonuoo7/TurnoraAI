using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Turnora.Notification.Api;
using Turnora.Observability;
using Xunit;

namespace Turnora.Services.Tests;

public sealed class DiagnosticsTests
{
    [Fact]
    public async Task MissingMigrationBlocksReadinessButKeepsLivenessAndDiagnostics()
    {
        using var host = new NotificationProbeFixture();
        using var client = host.CreateClient();
        Assert.Equal("Healthy", await client.GetStringAsync("/health/ready"));
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoticeDb>();
            // Simulate deployment with an old store in a disposable fixture.
            await db.Database.ExecuteSqlRawAsync("DELETE FROM \"__EFMigrationsHistory\"");
        }
        using var response = await client.GetAsync("/health/ready");
        Assert.Equal(503, (int)response.StatusCode);
        var report = await response.Content.ReadAsStringAsync();
        Assert.Contains("migration_pending", report);
        Assert.DoesNotContain(".db", report);
        Assert.DoesNotContain("amqp", report);
        Assert.Contains("amqp", await client.GetStringAsync("/health/details"));
        Assert.Equal("Healthy", await client.GetStringAsync("/health/live"));
    }

    [Fact]
    public async Task StoreProbeDetectsInaccessibleReadOnlyDatabase()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.db");
        var options = new DbContextOptionsBuilder<NoticeDb>().UseSqlite($"Data Source={path};Mode=ReadOnly").Options;
        await using var db = new NoticeDb(options);
        var result = await StoreProbe<NoticeDb>.Check(db, CancellationToken.None);
        Assert.Equal("unreachable", result.Description);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void DelayedPublicationAndConsumptionKeepTheOriginalRequestParent()
    {
        using var listener = new ActivityListener {
            ShouldListenTo = source => source.Name == Telemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        using var request = new Activity("dispatch").SetIdFormat(ActivityIdFormat.W3C).Start();
        request.Stop();
        using var publish = Telemetry.Message("visit.publish", ActivityKind.Producer, request.Id, "events");
        Assert.NotNull(publish);
        publish.Stop();
        using var consume = Telemetry.Message("notification.consume", ActivityKind.Consumer, publish.Id, "inbox");
        Assert.NotNull(consume);
        Assert.Equal(request.TraceId, consume.TraceId);
        Assert.Equal(request.SpanId, publish.ParentSpanId);
        Assert.Equal(publish.SpanId, consume.ParentSpanId);
        Assert.Equal("rabbitmq", consume.GetTagItem("messaging.system"));
    }
}
