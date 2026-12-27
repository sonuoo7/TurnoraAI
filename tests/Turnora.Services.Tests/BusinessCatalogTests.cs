using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Turnora.Business.Application;
using Turnora.Business.Domain;
using Turnora.Identity.Application;
using Xunit;

namespace Turnora.Services.Tests;

public sealed class BusinessFixture : WebApplicationFactory<Turnora.Business.Api.Program>
{
    public IdentityFixture Identity { get; } = new();
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("turnora-business-");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Business", $"Data Source={Path.Combine(directory.FullName, "business.db")};Pooling=False");
        builder.UseSetting("Jwt:PublicKeyPath", Path.Combine(Path.GetDirectoryName(Identity.PrivateKey)!, "public.pem"));
        builder.UseSetting("Business:Profiles:0:BusinessId", Identity.Business.ToString());
        builder.UseSetting("Business:Profiles:0:DisplayName", "First counter");
        builder.UseSetting("Business:Profiles:1:BusinessId", Identity.OtherBusiness.ToString());
        builder.UseSetting("Business:Profiles:1:DisplayName", "Second counter");
        builder.ConfigureTestServices(services => services.AddHttpClient("identity-session")
            .ConfigurePrimaryHttpMessageHandler(() => Identity.Server.CreateHandler()));
    }

    public async Task<string> Login(string email, Guid tenant)
    {
        using var client = Identity.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/token", new { login = email, password = Identity.Password, businessId = tenant });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenPair>())!.AccessToken;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { Identity.Dispose(); if (directory.Exists) directory.Delete(true); }
    }
}

public sealed class BusinessCatalogTests(BusinessFixture host) : IClassFixture<BusinessFixture>
{
    private const string Path = "/api/v1/offerings";
    private static Task<HttpResponseMessage> Create(HttpClient client, Guid key, string name = "Consultation")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = JsonContent.Create(new { name, durationMinutes = 30, checklist = new[] { "Bring charger", "Bring device" } })
        };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return client.SendAsync(request);
    }

    [Fact]
    public async Task ConcurrentRetryCreatesOneOfferingAndChangedBodyConflicts()
    {
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", await host.Login("owner@example.test", host.Identity.Business));
        var key = Guid.NewGuid();
        var results = await Task.WhenAll(Create(client, key), Create(client, key));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var first = await results[0].Content.ReadFromJsonAsync<Offering>();
        var replay = await results[1].Content.ReadFromJsonAsync<Offering>();
        Assert.Equal(first!.OfferingId, replay!.OfferingId);
        Assert.Equal(first.Checklist, replay.Checklist);
        Assert.Equal(HttpStatusCode.Conflict, (await Create(client, key, "Changed")).StatusCode);
        var list = await client.GetFromJsonAsync<CatalogList>(Path);
        Assert.Single(list!.Items, item => item.OfferingId == first.OfferingId);
    }

    [Fact]
    public async Task TenantScopesProfileListLookupAndReceipt()
    {
        using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Path)).StatusCode);
        var key = Guid.NewGuid();
        client.DefaultRequestHeaders.Authorization = new("Bearer", await host.Login("owner@example.test", host.Identity.Business));
        var created = await (await Create(client, key)).Content.ReadFromJsonAsync<Offering>();
        var lookup = "/internal/v1/offerings/" + created!.OfferingId;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(lookup)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", await host.Login("second@example.test", host.Identity.OtherBusiness));
        client.DefaultRequestHeaders.Add("X-Business-Id", host.Identity.Business.ToString());
        var profile = await client.GetFromJsonAsync<BusinessProfile>("/api/v1/business");
        Assert.Equal(host.Identity.OtherBusiness, profile!.BusinessId);
        Assert.DoesNotContain((await client.GetFromJsonAsync<CatalogList>(Path))!.Items, x => x.OfferingId == created.OfferingId);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(lookup)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Create(client, key, "Other tenant")).StatusCode);
    }

    [Fact]
    public async Task OperatorReadsButCannotCreateAndLogoutEndsAccess()
    {
        using var client = host.CreateClient();
        var token = await host.Login("staff@example.test", host.Identity.Business);
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Create(client, Guid.NewGuid())).StatusCode);
        using var identity = host.Identity.CreateClient();
        identity.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.NoContent, (await identity.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Path)).StatusCode);
    }

    [Fact]
    public async Task CreateRequiresUuidAndRejectsInvalidDetails()
    {
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", await host.Login("owner@example.test", host.Identity.Business));
        var invalid = await client.PostAsJsonAsync(Path, new { name = "Intake", durationMinutes = 15, checklist = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Create(client, Guid.NewGuid(), "   ")).StatusCode);
    }

    [Fact]
    public async Task CustomersSharePreparationDataOnlyWithinTheirBusiness()
    {
        using var identity = host.Identity.CreateClient();
        using var client = host.CreateClient();
        identity.DefaultRequestHeaders.Authorization = new("Bearer", await host.Login("owner@example.test", host.Identity.Business));
        client.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        var created = await (await Create(client, Guid.NewGuid())).Content.ReadFromJsonAsync<Offering>();
        foreach (var email in new[] { "first-customer@example.test", "next-customer@example.test" })
        {
            var registered = await identity.PostAsJsonAsync("/api/v1/auth/register", new { email, password = host.Identity.Password });
            Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
            client.DefaultRequestHeaders.Authorization = new("Bearer", await host.Login(email, host.Identity.Business));
            var item = await client.GetFromJsonAsync<Offering>("/internal/v1/offerings/" + created!.OfferingId);
            Assert.Equal(created.Checklist, item!.Checklist);
            Assert.Equal(HttpStatusCode.Forbidden, (await Create(client, Guid.NewGuid())).StatusCode);
        }
    }

    [Fact]
    public async Task IdentityOutageLeavesCatalogUnchanged()
    {
        using var unavailable = host.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddHttpClient("identity-session").ConfigurePrimaryHttpMessageHandler(() => new OfflineIdentity())));
        using var client = unavailable.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", await host.Login("owner@example.test", host.Identity.Business));
        var response = await Create(client, Guid.NewGuid(), "Unavailable service");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
        using var normal = host.CreateClient();
        normal.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        Assert.DoesNotContain((await normal.GetFromJsonAsync<CatalogList>(Path))!.Items, o => o.Name == "Unavailable service");
    }

    private sealed class OfflineIdentity : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("Identity offline"));
    }
}

public sealed class OfferingRuleTests
{
    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(241, 1, 1)]
    [InlineData(30, 13, 1)]
    [InlineData(30, 1, 161)]
    [InlineData(30, 1, 0)]
    public void RejectsInvalidDurationOrChecklist(int minutes, int count, int length) =>
        Assert.Throws<InvalidOffering>(() => new OfferingDetails("Repair", minutes, Enumerable.Repeat(new string('a', length), count).ToArray()));

    [Fact]
    public void NormalizesTextAndPreservesOrder()
    {
        var item = new OfferingDetails(" Intake ", 240, [" Charger ", " Device "]);
        Assert.Equal("Intake", item.Name);
        Assert.Equal(new[] { "Charger", "Device" }, item.Checklist);
    }
}
