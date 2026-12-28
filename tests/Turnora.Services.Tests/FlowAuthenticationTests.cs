using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.IdentityModel.Tokens;
using Turnora.Security;
using Xunit;

namespace Turnora.Services.Tests;

public sealed class FlowAuthenticationTests
{
    [Theory]
    [InlineData("/api/v1/notifications", "GET")]
    [InlineData("/hubs/v1/flow/negotiate", "POST")]
    public async Task NotificationRejectsExpiredCredentialsWithoutIdentity(string path, string method)
    {
        using var identity = new IdentityFixture();
        using var host = new NotificationProbeFixture();
        using var app = host.WithWebHostBuilder(b => b.UseSetting("Jwt:PublicKeyPath",
            Path.Combine(Path.GetDirectoryName(identity.PrivateKey)!, "public.pem")));
        using var client = app.CreateClient();
        var claims = new[] { "sub", "sid", "business_id", "jti" }.Select(name =>
            new Claim(name, Guid.NewGuid().ToString())).Append(new Claim("role","Customer"));
        var key = BearerSecurity.LoadKey(identity.PrivateKey,true);
        var credential = new JwtSecurityToken("turnora-identity","turnora-api",claims,
            DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMinutes(-1),
            new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            new JwtSecurityTokenHandler().WriteToken(credential));
        using var request = new HttpRequestMessage(new HttpMethod(method),path);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized,response.StatusCode);
    }
}
