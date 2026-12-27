using Turnora.Identity.Domain;

namespace Turnora.Identity.Application;

public sealed class IdentityService(IIdentityStore store, ICredentials credentials, ITokens tokens,
    TokenPolicy policy, TimeProvider clock)
{
    private long Now => clock.GetUtcNow().ToUnixTimeMilliseconds();

    public Task<Profile> Register(Session owner, string email, string password, CancellationToken ct)
    {
        email = Input.Email(email);
        Input.Password(password, true);
        return store.Write(async () =>
        {
            if (owner.Role != "Owner" || !await store.Active(owner, Now, ct))
                throw new IdentityFault(403, "forbidden");
            if (await store.ByEmail(email.ToUpperInvariant(), ct) != null)
                throw new IdentityFault(409, "registration_conflict");
            var user = CreateUser(email, password);
            store.Add(new UserRole { UserId = user.Id, BusinessId = owner.BusinessId, RoleName = "Customer" });
            Audit("customer_registered", owner.BusinessId, user.Id, owner.UserId);
            return new Profile(user.Id, owner.BusinessId, email, "Customer");
        }, ct);
    }

    // Called only by the trusted startup configuration. Never attach an existing account
    // to a new tenant or promote it merely because its email matches a bootstrap entry.
    public Task Bootstrap(Guid business, string email, string password, string role, CancellationToken ct)
    {
        email = Input.Email(email);
        Input.Password(password, true);
        if (business == Guid.Empty || role is not ("Owner" or "Operator"))
            throw new InvalidOperationException("Invalid bootstrap membership.");
        return store.Write(async () =>
        {
            var existing = await store.ByEmail(email.ToUpperInvariant(), ct);
            if (existing != null)
            {
                var membership = await store.Membership(existing.Id, business, ct);
                if (membership?.RoleName != role) throw new InvalidOperationException("Bootstrap membership conflicts with an existing account.");
                return false;
            }
            var user = CreateUser(email, password);
            store.Add(new UserRole { UserId = user.Id, BusinessId = business, RoleName = role });
            Audit("staff_provisioned", business, user.Id);
            return true;
        }, ct);
    }

    private User CreateUser(string email, string password)
    {
        var user = new User { Email = email, NormalizedEmail = email.ToUpperInvariant(), PasswordHash = "" };
        user.PasswordHash = credentials.Hash(user, password);
        store.Add(user);
        return user;
    }

    public async Task<TokenPair> Login(Guid business, string email, string password, CancellationToken ct)
    {
        var normalized = Input.Email(email).ToUpperInvariant();
        Input.Password(password, false);
        if (business == Guid.Empty) throw new IdentityFault(400, "invalid_business");
        var result = await store.Write(async () =>
        {
            var user = await store.ByEmail(normalized, ct);
            var valid = credentials.Verify(user, password);
            var membership = user == null ? null : await store.Membership(user.Id, business, ct);
            var now = Now;
            var accepted = valid && membership != null && !user!.IsLocked(now);
            store.Add(new LoginAttempt { UserId = user?.Id, BusinessId = business, At = now, Success = accepted });
            if (!accepted)
            {
                if (!valid && membership != null && !user!.IsLocked(now))
                {
                    user.Failed(now, 5, TimeSpan.FromMinutes(15));
                    if (user.IsLocked(now)) Audit("account_locked", business, user.Id);
                }
                Audit("login_denied", business, user?.Id);
                return null;
            }
            user!.ResetFailures();
            Audit("login_succeeded", business, user.Id, user.Id);
            return Issue(new Session(user.Id, business, Guid.NewGuid(), membership!.RoleName),
                clock.GetUtcNow().AddDays(policy.RefreshDays).ToUnixTimeMilliseconds());
        }, ct);
        return result ?? throw IdentityFault.Denied();
    }

    public async Task<TokenPair> Rotate(string? raw, CancellationToken ct)
    {
        if (raw?.Length != 43) throw IdentityFault.Denied();
        var result = await store.Write(async () =>
        {
            var old = await store.FindToken(tokens.Digest(raw), ct);
            if (old == null) return null;
            if (old.ConsumedAt.HasValue)
            {
                await store.Revoke(old.FamilyId, Now, ct);
                Audit("refresh_replay", old.BusinessId, old.UserId);
                return null;
            }
            if (old.RevokedAt.HasValue || old.ExpiresAt <= Now) return null;
            var membership = await store.Membership(old.UserId, old.BusinessId, ct);
            if (membership == null) return null;
            old.ConsumedAt = Now;
            Audit("refresh_rotated", old.BusinessId, old.UserId);
            return Issue(new Session(old.UserId, old.BusinessId, old.FamilyId, membership.RoleName), old.ExpiresAt);
        }, ct);
        return result ?? throw IdentityFault.Denied();
    }

    public Task Logout(Session session, CancellationToken ct) => store.Write(async () =>
    {
        await store.Revoke(session.FamilyId, Now, ct);
        Audit("logout", session.BusinessId, session.UserId, session.UserId);
        return true;
    }, ct);

    private TokenPair Issue(Session session, long expiry)
    {
        var raw = tokens.NewRefresh();
        store.Add(new RefreshToken { Hash = tokens.Digest(raw), FamilyId = session.FamilyId,
            BusinessId = session.BusinessId, UserId = session.UserId, ExpiresAt = expiry });
        return new TokenPair(tokens.Access(session, clock.GetUtcNow(), policy.AccessMinutes), "Bearer", policy.AccessMinutes * 60, raw);
    }

    private void Audit(string action, Guid business, Guid? subject, Guid? actor = null) =>
        store.Add(new SecurityAudit { Action = action, BusinessId = business, SubjectId = subject, ActorId = actor, At = Now });
}
