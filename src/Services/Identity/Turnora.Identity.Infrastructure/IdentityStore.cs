using Microsoft.EntityFrameworkCore;
using Turnora.Identity.Application;
using Turnora.Identity.Domain;

namespace Turnora.Identity.Infrastructure;

public sealed class IdentityStore(IdentityDb db) : IIdentityStore
{
    public async Task<T> Write<T>(Func<Task<T>> work, CancellationToken ct)
    {
        // The SQLite provider starts an immediate transaction, serializing competing writers.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await work();
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public Task<User?> ByEmail(string normalized, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(x => x.NormalizedEmail == normalized, ct);

    public Task<UserRole?> Membership(Guid user, Guid business, CancellationToken ct) =>
        db.UserRoles.SingleOrDefaultAsync(x => x.UserId == user && x.BusinessId == business, ct);

    public Task<Profile?> Profile(Guid user, Guid business, CancellationToken ct) =>
        (from m in db.UserRoles join u in db.Users on m.UserId equals u.Id
         where m.UserId == user && m.BusinessId == business
         select new Profile(u.Id, m.BusinessId, u.Email, m.RoleName)).SingleOrDefaultAsync(ct);

    public Task<RefreshToken?> FindToken(string hash, CancellationToken ct) =>
        db.RefreshTokens.SingleOrDefaultAsync(x => x.Hash == hash, ct);

    public Task<bool> Active(Session session, long now, CancellationToken ct) =>
        db.RefreshTokens.AnyAsync(x => x.FamilyId == session.FamilyId && x.BusinessId == session.BusinessId
            && x.UserId == session.UserId && x.RevokedAt == null && x.ConsumedAt == null && x.ExpiresAt > now
            && db.UserRoles.Any(m => m.BusinessId == x.BusinessId && m.UserId == x.UserId && m.RoleName == session.Role), ct);

    public Task Revoke(Guid family, long now, CancellationToken ct) =>
        db.RefreshTokens.Where(x => x.FamilyId == family && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);

    public void Add<T>(T row) where T : class => db.Add(row);
}
