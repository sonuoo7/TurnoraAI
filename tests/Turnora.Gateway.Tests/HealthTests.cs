using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Turnora.Gateway.Tests;

public abstract class HostProbes<TProgram> : IClassFixture<WebApplicationFactory<TProgram>>
    where TProgram : class
{
    protected WebApplicationFactory<TProgram> Factory { get; }

    protected HostProbes(WebApplicationFactory<TProgram> factory) => Factory = factory;

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task ProbeReportsHealthy(string path)
    {
        using var client = Factory.CreateClient();
        using var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}

public sealed class GatewayTests(WebApplicationFactory<Turnora.Gateway.Program> factory)
    : HostProbes<Turnora.Gateway.Program>(factory)
{
    [Fact]
    public async Task MissingProductionVerificationKeyFailsOnlyReadiness()
    {
        using var host = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Jwt:PublicKeyPath", "");
        });
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/health/ready");
        Assert.Equal(503, (int)response.StatusCode);
        Assert.Contains("key_unavailable", await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", await client.GetStringAsync("/health/live"));
    }

    [Theory]
    [InlineData("/api/v1/auth/me", 401, "authentication_failed")]
    [InlineData("/private/unknown", 404, "not_found")]
    public async Task ProblemCorrelatesWithoutEchoingInput(string path, int status, string code)
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path + "?hint=private-value");
        request.Headers.Add("X-Correlation-ID", "untrusted-value");
        using var response = await client.SendAsync(request);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-value", body);
        using var json = System.Text.Json.JsonDocument.Parse(body);
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        var id = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.Matches("^[0-9a-f]{32}$", id);
        Assert.Equal(id, json.RootElement.GetProperty("traceId").GetString());
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
