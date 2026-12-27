using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Turnora.Services.Tests;

public sealed class IdentityFixture : WebApplicationFactory<Turnora.Identity.Api.Program>
{
    public Guid Business { get; } = Guid.NewGuid();
    public Guid OtherBusiness { get; } = Guid.NewGuid();
    public string Password { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("turnora-identity-");
    public string PrivateKey => Path.Combine(directory.FullName, "private.pem");

    public IdentityFixture()
    {
        using var rsa = RSA.Create(2048);
        File.WriteAllText(PrivateKey, rsa.ExportPkcs8PrivateKeyPem());
        File.WriteAllText(Path.Combine(directory.FullName, "public.pem"), rsa.ExportSubjectPublicKeyInfoPem());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Identity", $"Data Source={Path.Combine(directory.FullName, "identity.db")};Pooling=False");
        builder.UseSetting("Jwt:PrivateKeyPath", PrivateKey);
        builder.UseSetting("Jwt:PublicKeyPath", Path.Combine(directory.FullName, "public.pem"));
        SetStaff(builder, 0, Business, "owner@example.test", "Owner");
        SetStaff(builder, 1, OtherBusiness, "second@example.test", "Owner");
        SetStaff(builder, 2, Business, "staff@example.test", "Operator");
    }

    private void SetStaff(IWebHostBuilder host, int index, Guid business, string email, string role)
    {
        var prefix = $"Identity:Bootstrap:{index}:";
        host.UseSetting(prefix + "BusinessId", business.ToString());
        host.UseSetting(prefix + "Email", email);
        host.UseSetting(prefix + "Password", Password);
        host.UseSetting(prefix + "Role", role);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && directory.Exists) directory.Delete(true);
    }
}
