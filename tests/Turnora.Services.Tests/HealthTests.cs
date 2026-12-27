using Microsoft.AspNetCore.Mvc.Testing;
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

public sealed class QueueTests(WebApplicationFactory<Turnora.Queue.Api.Program> factory)
    : HostProbes<Turnora.Queue.Api.Program>(factory) { }

public sealed class NotificationTests(WebApplicationFactory<Turnora.Notification.Api.Program> factory)
    : HostProbes<Turnora.Notification.Api.Program>(factory) { }

public sealed class IntelligenceTests(WebApplicationFactory<Turnora.Intelligence.Api.Program> factory)
    : HostProbes<Turnora.Intelligence.Api.Program>(factory) { }
