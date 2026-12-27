using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Turnora.Identity.Application;
using Turnora.Identity.Domain;

namespace Turnora.Identity.Infrastructure;

public sealed class Credentials : ICredentials
{
    private readonly PasswordHasher<User> hasher = new();
    private readonly User dummy = new() { Email = "", NormalizedEmail = "", PasswordHash = "" };

    public Credentials() => dummy.PasswordHash = Hash(dummy, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    public string Hash(User user, string password) => hasher.HashPassword(user, password);
    public bool Verify(User? user, string password)
    {
        var target = user ?? dummy;
        return hasher.VerifyHashedPassword(target, target.PasswordHash, password) != PasswordVerificationResult.Failed && user != null;
    }
}
