namespace Turnora.Identity.Domain;

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public required string PasswordHash { get; set; }
    public int FailedLogins { get; private set; }
    public long? LockedUntil { get; private set; }

    public bool IsLocked(long now) => LockedUntil > now;

    public void Failed(long now, int limit, TimeSpan duration)
    {
        if (LockedUntil <= now) ResetFailures();
        if (++FailedLogins >= limit) LockedUntil = now + (long)duration.TotalMilliseconds;
    }

    public void ResetFailures() { FailedLogins = 0; LockedUntil = null; }
}

public sealed class Role
{
    public required string Name { get; set; }
}

public sealed class UserRole
{
    public Guid UserId { get; set; }
    public Guid BusinessId { get; set; }
    public required string RoleName { get; set; }
}

public sealed class RefreshToken
{
    public required string Hash { get; set; }
    public Guid FamilyId { get; set; }
    public Guid UserId { get; set; }
    public Guid BusinessId { get; set; }
    public long ExpiresAt { get; set; }
    public long? ConsumedAt { get; set; }
    public long? RevokedAt { get; set; }
}

public sealed class LoginAttempt
{
    public long Id { get; set; }
    public Guid? UserId { get; set; }
    public Guid BusinessId { get; set; }
    public long At { get; set; }
    public bool Success { get; set; }
}

public sealed class SecurityAudit
{
    public long Id { get; set; }
    public Guid? ActorId { get; set; }
    public Guid BusinessId { get; set; }
    public Guid? SubjectId { get; set; }
    public required string Action { get; set; }
    public long At { get; set; }
}
