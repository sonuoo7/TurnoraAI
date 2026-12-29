using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Turnora.Security;

public static class BearerSecurity
{
    public static string Issuer(IConfiguration config) => config["Jwt:Issuer"] ?? "turnora-identity";
    public static string Audience(IConfiguration config) => config["Jwt:Audience"] ?? "turnora-api";

    public static RsaSecurityKey LoadKey(string path, bool signing)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(path));
        if (rsa.KeySize < 2048) throw new InvalidOperationException("JWT requires an RSA key of at least 2048 bits.");
        return new RsaSecurityKey(rsa.ExportParameters(signing));
    }

    public static void AddTurnoraBearer(this IServiceCollection services, IConfiguration config)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.IncludeErrorDetails = false;
            var path = config["Jwt:PublicKeyPath"];
            options.TokenValidationParameters = new()
            {
                ValidIssuer = Issuer(config), ValidAudience = Audience(config),
                ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true,
                ValidateIssuerSigningKey = true, RequireSignedTokens = true, RequireExpirationTime = true,
                IssuerSigningKey = string.IsNullOrWhiteSpace(path) ? null : LoadKey(path, false),
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256], ClockSkew = TimeSpan.Zero,
                RoleClaimType = "role", NameClaimType = "sub"
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var request = context.Request;
                    if (request.Path == "/hubs/v1/flow" && context.HttpContext.WebSockets.IsWebSocketRequest
                        && request.Query.TryGetValue("access_token", out var token) && token.Count == 1)
                        context.Token = token[0];
                    return Task.CompletedTask;
                },
                OnTokenValidated = context =>
                {
                    foreach (var type in new[] { "sub", "business_id", "sid", "jti" })
                    {
                        if (!Guid.TryParse(context.Principal?.FindFirst(type)?.Value, out var id) || id == Guid.Empty)
                            context.Fail("Invalid identity.");
                    }
                    if (context.Principal?.FindFirst("role")?.Value is not ("Owner" or "Operator" or "Customer"))
                        context.Fail("Invalid membership.");
                    return Task.CompletedTask;
                }
            };
        });
        services.AddAuthorizationBuilder()
            .AddPolicy("Owner", p => p.RequireAuthenticatedUser().RequireRole("Owner"))
            .AddPolicy("Operator", p => p.RequireAuthenticatedUser().RequireRole("Owner", "Operator"))
            .AddPolicy("Customer", p => p.RequireAuthenticatedUser().RequireRole("Customer"));
    }
}
