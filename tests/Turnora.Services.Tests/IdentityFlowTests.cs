using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Turnora.Identity.Application;
using Turnora.Identity.Domain;
using Turnora.Identity.Infrastructure;
using Turnora.Security;
using Xunit;

namespace Turnora.Services.Tests;

public sealed class IdentityFlowTests : IDisposable
{
    private readonly IdentityFixture host = new();
    private readonly HttpClient client;
    private const string Auth = "/api/v1/auth/";
    public IdentityFlowTests() => client = host.CreateClient();
    public void Dispose() { client.Dispose(); host.Dispose(); }

    private Task<HttpResponseMessage> Login(string login, Guid business, string? password = null) =>
        client.PostAsJsonAsync(Auth + "token", new { login, password = password ?? host.Password, businessId = business });

    private async Task<TokenPair> Tokens(string email, Guid tenant)
    {
        using var response = await Login(email, tenant);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenPair>())!;
    }

    private void Authenticate(string jwt) => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
    private Task<HttpResponseMessage> Register(string email) => client.PostAsJsonAsync(Auth + "register", new { email, password = host.Password });
    private Task<HttpResponseMessage> Refresh(string token) => client.PostAsJsonAsync(Auth + "refresh", new { refreshToken = token });

    [Fact]
    public async Task RegistrationUsesOwnersTenantAndCustomerRole()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Register("new@example.test")).StatusCode);
        Authenticate((await Tokens("owner@example.test", host.Business)).AccessToken);
        var created = await Register("new@example.test");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var profile = (await created.Content.ReadFromJsonAsync<Profile>())!;
        Assert.Equal(host.Business, profile.BusinessId);
        Assert.Equal("Customer", profile.Role);
        Assert.Equal(HttpStatusCode.Conflict, (await Register("NEW@example.test")).StatusCode);
        var overrideAttempt = await client.PostAsJsonAsync(Auth + "register", new {
            email = "bad@example.test", password = host.Password, role = "Owner", businessId = host.OtherBusiness });
        Assert.Equal(HttpStatusCode.BadRequest, overrideAttempt.StatusCode);
        var customer = await Tokens("new@example.test", host.Business);
        Authenticate(customer.AccessToken);
        Assert.Equal(profile, await client.GetFromJsonAsync<Profile>(Auth + "me"));
        Assert.Equal(profile, await client.GetFromJsonAsync<Profile>(Auth + $"me?userId={Guid.NewGuid()}&businessId={host.OtherBusiness}"));
        Assert.Equal(HttpStatusCode.Forbidden, (await Register("peer@example.test")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/internal/v1/customers/" + profile.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(profile.Email, host.OtherBusiness)).StatusCode);
        Authenticate((await Tokens("staff@example.test", host.Business)).AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/internal/v1/customers/" + profile.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Register("staff-created@example.test")).StatusCode);
        Authenticate((await Tokens("second@example.test", host.OtherBusiness)).AccessToken);
        client.DefaultRequestHeaders.Add("X-Business-Id", host.Business.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/internal/v1/customers/" + profile.UserId)).StatusCode);
    }

    [Fact]
    public async Task ReuseRevokesOnlyTheAffectedFamilyAndStoresDigests()
    {
        var first = await Tokens("owner@example.test", host.Business);
        var independent = await Tokens("owner@example.test", host.Business);
        var rotated = (await (await Refresh(first.RefreshToken)).Content.ReadFromJsonAsync<TokenPair>())!;
        Assert.NotEqual(first.RefreshToken, rotated.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(first.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(rotated.RefreshToken)).StatusCode);
        Authenticate(rotated.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Auth + "me")).StatusCode);
        Authenticate(independent.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Auth + "me")).StatusCode);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var stored = await db.RefreshTokens.Select(t => t.Hash).ToListAsync();
        Assert.Contains(scope.ServiceProvider.GetRequiredService<ITokens>().Digest(first.RefreshToken), stored);
        Assert.DoesNotContain(first.RefreshToken, stored);
        Assert.True(await db.Set<SecurityAudit>().AnyAsync(a => a.Action == "refresh_replay"));
        Assert.NotEqual(host.Password, (await db.Users.FirstAsync()).PasswordHash);
    }

    [Fact]
    public async Task ConcurrentRotationHasOneWinnerAndReplayRevokesIt()
    {
        var pair = await Tokens("owner@example.test", host.Business);
        var attempts = await Task.WhenAll(Refresh(pair.RefreshToken), Refresh(pair.RefreshToken));
        var winner = Assert.Single(attempts, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(attempts, r => r.StatusCode == HttpStatusCode.Unauthorized);
        var issued = (await winner.Content.ReadFromJsonAsync<TokenPair>())!;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(issued.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task LogoutInvalidatesAccessAndRefresh()
    {
        var pair = await Tokens("owner@example.test", host.Business);
        Authenticate(pair.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(Auth + "logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Auth + "me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(pair.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task LockoutIsPersistentAndUsesGenericFailure()
    {
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Login("owner@example.test", host.Business, "incorrect")).StatusCode);
        var locked = await Login("owner@example.test", host.Business);
        var unknown = await Login("absent@example.test", host.Business);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal(locked.StatusCode, unknown.StatusCode);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        Assert.Equal(7, await db.Set<LoginAttempt>().CountAsync());
        Assert.True(await db.Set<SecurityAudit>().AnyAsync(a => a.Action == "account_locked"));
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("signature")]
    public async Task InvalidJwtCannotReadProfile(string defect)
    {
        var valid = await Tokens("owner@example.test", host.Business);
        var handler = new JwtSecurityTokenHandler();
        var claims = handler.ReadJwtToken(valid.AccessToken).Claims.Where(c => c.Type is "sub" or "sid" or "role" or "business_id" or "jti");
        using var other = System.Security.Cryptography.RSA.Create(2048);
        var key = defect == "signature" ? new RsaSecurityKey(other) : BearerSecurity.LoadKey(host.PrivateKey, true);
        var token = new JwtSecurityToken(defect == "issuer" ? "other" : "turnora-identity",
            defect == "audience" ? "other" : "turnora-api", claims, DateTime.UtcNow.AddHours(-1),
            defect == "expired" ? DateTime.UtcNow.AddMinutes(-1) : DateTime.UtcNow.AddMinutes(1),
            new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        Authenticate(handler.WriteToken(token));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Auth + "me")).StatusCode);
    }

    [Fact]
    public async Task LoginRateLimitReturnsProblem()
    {
        for (var i = 0; i < 30; i++)
            await Login("invalid", host.Business);
        var limited = await Login("invalid", host.Business);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task RegistrationRateLimitIsBoundToOwner()
    {
        Authenticate((await Tokens("owner@example.test", host.Business)).AccessToken);
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await Register("invalid")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Register("valid@example.test")).StatusCode);
        Authenticate((await Tokens("second@example.test", host.OtherBusiness)).AccessToken);
        Assert.Equal(HttpStatusCode.Created, (await Register("valid@example.test")).StatusCode);
    }

    [Fact]
    public async Task ExpiredRefreshFamilyCannotRotate()
    {
        var pair = await Tokens("owner@example.test", host.Business);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        await db.RefreshTokens.ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, 0L));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(pair.RefreshToken)).StatusCode);
    }
}

public sealed class AccountRuleTests
{
    [Fact]
    public void LockExpiresAtBoundaryAndRestartsFailureCount()
    {
        var user = new User { Email = "", NormalizedEmail = "", PasswordHash = "" };
        user.Failed(1000, 1, TimeSpan.FromSeconds(1));
        Assert.True(user.IsLocked(1999));
        Assert.False(user.IsLocked(2000));
        user.Failed(2000, 5, TimeSpan.FromSeconds(1));
        Assert.Equal(1, user.FailedLogins);
    }

    [Fact]
    public void PasswordHashesAreSaltedAndVerifiable()
    {
        var credentials = new Credentials();
        var user = new User { Email = "", NormalizedEmail = "", PasswordHash = "" };
        var password = Guid.NewGuid().ToString();
        user.PasswordHash = credentials.Hash(user, password);
        Assert.NotEqual(user.PasswordHash, credentials.Hash(user, password));
        Assert.True(credentials.Verify(user, password));
        Assert.False(credentials.Verify(user, password + "x"));
    }
}
