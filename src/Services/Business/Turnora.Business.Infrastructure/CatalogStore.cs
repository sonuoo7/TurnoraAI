using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Turnora.Business.Application;
using Turnora.Business.Domain;

namespace Turnora.Business.Infrastructure;

public sealed class CatalogStore(BusinessDb db, TimeProvider clock) : ICatalogStore
{
    private const string Operation = "v1.offerings.create";
    public Task<BusinessProfile?> Profile(Guid tenant, CancellationToken ct) =>
        db.Businesses.Where(b => b.BusinessId == tenant)
            .Select(b => new BusinessProfile(b.BusinessId, b.DisplayName)).SingleOrDefaultAsync(ct);

    private static Offering View(OfferingRow row) => new(row.OfferingId, row.Name, row.DurationMinutes,
        JsonSerializer.Deserialize<string[]>(row.ChecklistJson)!);

    public async Task<List<Offering>> List(Guid tenant, CancellationToken ct) =>
        (await db.Offerings.AsNoTracking().Where(o => o.BusinessId == tenant)
            .OrderBy(o => o.Name).ThenBy(o => o.OfferingId).ToListAsync(ct)).Select(View).ToList();

    public async Task<Offering?> Find(Guid tenant, Guid offering, CancellationToken ct)
    {
        var row = await db.Offerings.AsNoTracking().SingleOrDefaultAsync(o => o.BusinessId == tenant && o.OfferingId == offering, ct);
        return row is null ? null : View(row);
    }

    public async Task<CreateResult> Create(Guid tenant, Guid actor, Guid key, OfferingDetails details, CancellationToken ct)
    {
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(details)));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var prior = await db.CommandReceipts.FindAsync([tenant, actor, Operation, key], ct);
        if (prior != null)
        {
            if (prior.Fingerprint != fingerprint) throw new CatalogFault(409, "key_reused");
            return new(prior.Status, JsonSerializer.Deserialize<Offering>(prior.Body)!);
        }
        if (!await db.Businesses.AnyAsync(b => b.BusinessId == tenant, ct)) throw new CatalogFault(404, "not_found");
        var row = new OfferingRow { BusinessId = tenant, OfferingId = Guid.NewGuid(), Name = details.Name,
            DurationMinutes = details.DurationMinutes, ChecklistJson = JsonSerializer.Serialize(details.Checklist) };
        var response = View(row);
        db.Offerings.Add(row);
        db.CommandReceipts.Add(new Receipt { BusinessId = tenant, ActorId = actor, Operation = Operation, Key = key,
            Fingerprint = fingerprint, Body = JsonSerializer.Serialize(response), Status = 201,
            CreatedAt = clock.GetUtcNow().ToUnixTimeMilliseconds() });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(201, response);
    }
}
