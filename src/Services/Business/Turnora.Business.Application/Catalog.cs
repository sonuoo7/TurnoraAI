using Turnora.Business.Domain;

namespace Turnora.Business.Application;

public sealed record BusinessProfile(Guid BusinessId, string DisplayName);
public sealed record Offering(Guid OfferingId, string Name, int DurationMinutes, string[] Checklist);
public sealed record CatalogList(IReadOnlyList<Offering> Items);
public sealed record CreateResult(int Status, Offering Body);
public sealed class CatalogFault(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

public interface ICatalogStore
{
    Task<BusinessProfile?> Profile(Guid tenant, CancellationToken ct);
    Task<List<Offering>> List(Guid tenant, CancellationToken ct);
    Task<Offering?> Find(Guid tenant, Guid offering, CancellationToken ct);
    Task<CreateResult> Create(Guid tenant, Guid actor, Guid key, OfferingDetails details, CancellationToken ct);
}

public sealed class Catalog(ICatalogStore store)
{
    public async Task<BusinessProfile> Profile(Guid tenant, CancellationToken ct) =>
        await store.Profile(tenant, ct) ?? throw new CatalogFault(404, "not_found");

    public async Task<CatalogList> List(Guid tenant, CancellationToken ct)
    {
        await Profile(tenant, ct);
        return new(await store.List(tenant, ct));
    }

    public async Task<Offering> Find(Guid tenant, Guid offering, CancellationToken ct) =>
        await store.Find(tenant, offering, ct) ?? throw new CatalogFault(404, "not_found");

    public Task<CreateResult> Create(Guid tenant, Guid actor, Guid key, string? name, int minutes,
        IReadOnlyList<string?>? checklist, CancellationToken ct)
    {
        if (key == Guid.Empty) throw new CatalogFault(400, "invalid_idempotency_key");
        return store.Create(tenant, actor, key, new OfferingDetails(name, minutes, checklist), ct);
    }
}
