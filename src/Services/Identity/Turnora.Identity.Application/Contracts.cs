using System.Net.Mail;
using Turnora.Identity.Domain;

namespace Turnora.Identity.Application;

public sealed record Profile(Guid UserId, Guid BusinessId, string Email, string Role);
public sealed record Session(Guid UserId, Guid BusinessId, Guid FamilyId, string Role);
public sealed record TokenPair(string AccessToken, string TokenType, int ExpiresIn, string RefreshToken);
public sealed record TokenPolicy(int AccessMinutes, int RefreshDays);
public sealed class IdentityFault(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public static IdentityFault Denied() => new(401, "authentication_failed");
}

public static class Input
{
    public static string Email(string? email)
    {
        var value = email?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 254 || !MailAddress.TryCreate(value, out var address)
            || address.Address != value) throw new IdentityFault(400, "invalid_email");
        return value;
    }

    public static void Password(string? password, bool registering)
    {
        if (string.IsNullOrEmpty(password) || password.Length > 128 || (registering && password.Length < 12))
            throw new IdentityFault(400, "invalid_password");
    }
}

public interface ICredentials
{
    string Hash(User user, string password);
    bool Verify(User? user, string password);
}

public interface ITokens
{
    string NewRefresh();
    string Digest(string token);
    string Access(Session session, DateTimeOffset issuedAt, int minutes);
}

public interface IIdentityStore
{
    Task<T> Write<T>(Func<Task<T>> work, CancellationToken ct);
    Task<User?> ByEmail(string normalized, CancellationToken ct);
    Task<UserRole?> Membership(Guid user, Guid business, CancellationToken ct);
    Task<Profile?> Profile(Guid user, Guid business, CancellationToken ct);
    Task<RefreshToken?> FindToken(string hash, CancellationToken ct);
    Task<bool> Active(Session session, long now, CancellationToken ct);
    Task Revoke(Guid family, long now, CancellationToken ct);
    void Add<T>(T row) where T : class;
}
