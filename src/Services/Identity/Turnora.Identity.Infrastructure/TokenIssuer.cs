using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Turnora.Identity.Application;
using Turnora.Security;

namespace Turnora.Identity.Infrastructure;

public sealed class TokenIssuer(IConfiguration config) : ITokens
{
    private readonly Lazy<SigningCredentials> signing = new(() =>
    {
        var privatePath = config["Jwt:PrivateKeyPath"];
        var publicPath = config["Jwt:PublicKeyPath"];
        if (privatePath is null || publicPath is null) throw new IdentityFault(503, "signing_unavailable");
        var key = BearerSecurity.LoadKey(privatePath, true);
        var verifier = BearerSecurity.LoadKey(publicPath, false);
        if (!key.ComputeJwkThumbprint().SequenceEqual(verifier.ComputeJwkThumbprint()))
            throw new InvalidOperationException("JWT key pair does not match.");
        return new SigningCredentials(key, SecurityAlgorithms.RsaSha256);
    });

    public string NewRefresh() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
    public void ValidateConfiguration() => _ = signing.Value;
    public string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public string Access(Session session, DateTimeOffset issuedAt, int minutes)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = BearerSecurity.Issuer(config), Audience = BearerSecurity.Audience(config),
            IssuedAt = issuedAt.UtcDateTime, NotBefore = issuedAt.UtcDateTime,
            Expires = issuedAt.AddMinutes(minutes).UtcDateTime, SigningCredentials = signing.Value,
            Subject = new ClaimsIdentity([
                new Claim("sub", session.UserId.ToString()), new Claim("business_id", session.BusinessId.ToString()),
                new Claim("sid", session.FamilyId.ToString()), new Claim("role", session.Role),
                new Claim("jti", Guid.NewGuid().ToString())])
        };
        return new JwtSecurityTokenHandler().CreateEncodedJwt(descriptor);
    }
}
