using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Turnora.Services.Tests;

public abstract class HostProbes<TProgram> : IClassFixture<WebApplicationFactory<TProgram>>
    where TProgram : class
{
    private readonly WebApplicationFactory<TProgram> factory;

    protected HostProbes(WebApplicationFactory<TProgram> factory) => this.factory = factory;

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task ProbeReportsHealthy(string path)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}

public sealed class IdentityTests(IdentityFixture factory)
    : HostProbes<Turnora.Identity.Api.Program>(factory), IClassFixture<IdentityFixture> { }

public sealed class BusinessTests(BusinessFixture factory)
    : HostProbes<Turnora.Business.Api.Program>(factory), IClassFixture<BusinessFixture> { }

public sealed class QueueProbeFixture : WebApplicationFactory<Turnora.Queue.Api.Program>
{
    private readonly string database = Path.Combine(Path.GetTempPath(), $"turnora-probe-{Guid.NewGuid()}.db");
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Queue", $"Data Source={database};Pooling=False");
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            foreach (var suffix in new[] { "", "-shm", "-wal" }) File.Delete(database + suffix);
    }
}
public sealed class QueueTests(QueueProbeFixture factory)
    : HostProbes<Turnora.Queue.Api.Program>(factory), IClassFixture<QueueProbeFixture> { }

public sealed class NotificationProbeFixture : WebApplicationFactory<Turnora.Notification.Api.Program>
{
    private readonly string database = Path.Combine(Path.GetTempPath(), $"turnora-notice-{Guid.NewGuid()}.db");
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Notification", $"Data Source={database};Pooling=False");
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            foreach (var suffix in new[] { "", "-shm", "-wal" }) File.Delete(database + suffix);
    }
}
public sealed class NotificationTests(NotificationProbeFixture factory)
    : HostProbes<Turnora.Notification.Api.Program>(factory), IClassFixture<NotificationProbeFixture> { }

public sealed class IntelligenceTests(WebApplicationFactory<Turnora.Intelligence.Api.Program> factory)
    : HostProbes<Turnora.Intelligence.Api.Program>(factory) { }
