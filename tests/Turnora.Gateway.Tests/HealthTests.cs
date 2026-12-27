using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Turnora.Gateway.Tests;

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

public sealed class GatewayTests(WebApplicationFactory<Turnora.Gateway.Program> factory)
    : HostProbes<Turnora.Gateway.Program>(factory) { }
