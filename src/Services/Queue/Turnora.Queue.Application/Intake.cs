using Turnora.Queue.Domain;

namespace Turnora.Queue.Application;

public sealed record Actor(Guid Tenant, Guid Subject, bool Customer);
public sealed record Snapshot(string Name, int DurationMinutes, string[] Checklist);
public sealed record Visit(Guid VisitId, Guid OfferingId, Guid CustomerId, Snapshot OfferingSnapshot, string State,
    int Version, DateTimeOffset? ReservedStartUtc, DateTimeOffset? ReservedEndUtc, DateTimeOffset? CheckedInAt,
    DateTimeOffset? StartedAt = null, DateTimeOffset? EndedAt = null, int? AheadCount = null,
    int? EstimatedWaitMinutes = null, DateTimeOffset? AsOfUtc = null, long? TokenNumber = null);
public sealed record Availability(string Zone, IReadOnlyList<Window> Items);
public sealed record IntakeCommand(Actor Actor, Guid Key, Guid CustomerId, Guid OfferingId, DateTimeOffset? Start)
{
    public string Operation => Start.HasValue ? "booked" : "walkedIn";
    public string Fingerprint => $"{CustomerId:D}/{OfferingId:D}/{Start?.UtcTicks}";
}
public sealed class IntakeFault(int status, string code) : Exception(code)
{
    public int Status => status;
    public string Code => Message;
}
public interface IDirectory
{
    Task<Snapshot> Offering(Guid id, CancellationToken ct);
    Task CheckCustomer(Guid id, CancellationToken ct);
}
public sealed record Board(Visit? Active, Visit[] Waiting, Visit[] Booked, Visit[] ClosedToday, DateTimeOffset AsOfUtc);
public sealed record FlowCommand(Actor Actor, Guid Key, FlowAction Action, Guid? VisitId, int? ExpectedVersion);

public interface IFlowStore
{
    Task<Board> Board(Guid tenant, CancellationToken ct);
    Task<Visit> Apply(FlowCommand command, CancellationToken ct);
}
public interface IIntakeStore
{
    Task<Visit?> Replay(IntakeCommand command, CancellationToken ct);
    Task<Visit> Insert(IntakeCommand command, Snapshot snapshot, CancellationToken ct);
    Task<Availability> Windows(Guid tenant, DateOnly date, CancellationToken ct);
    Task<Visit?> Read(Actor actor, Guid? id, CancellationToken ct);
}
public sealed class Intake(IIntakeStore store, IDirectory directory)
{
    public async Task<Visit> Submit(IntakeCommand command, CancellationToken ct)
    {
        if (command.Actor.Customer != command.Start.HasValue ||
            command.Actor.Customer && command.CustomerId != command.Actor.Subject)
            throw new IntakeFault(403, "forbidden");
        if (command.OfferingId == Guid.Empty || command.CustomerId == Guid.Empty || command.Key == Guid.Empty)
            throw new IntakeFault(400, "invalid_request");
        if (await store.Replay(command, ct) is {} prior) return prior;
        if (!command.Start.HasValue) await directory.CheckCustomer(command.CustomerId, ct);
        var snapshot = await directory.Offering(command.OfferingId, ct);
        return await store.Insert(command, snapshot, ct);
    }
}
