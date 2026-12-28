using System.Text.Json;

namespace Turnora.Contracts;

public sealed record VisitChange(Guid CustomerId, string? PreviousState, string State, string Action);
public sealed record VisitChanged(Guid EventId, string Type, int SchemaVersion, Guid BusinessId, Guid AggregateId,
    int AggregateVersion, DateTimeOffset OccurredAt, VisitChange Data)
{
    public static VisitChanged Parse(ReadOnlySpan<byte> utf8, string? messageId)
    {
        if (utf8.Length > 16384) throw new InvalidDataException("invalid_size");
        var e = JsonSerializer.Deserialize<VisitChanged>(utf8, JsonSerializerOptions.Web);
        if (e?.Data == null || e.SchemaVersion != 1 || e.Type != "VisitChanged" ||
            !Guid.TryParse(messageId, out var id) || id != e.EventId || id == Guid.Empty ||
            e.BusinessId == Guid.Empty || e.AggregateId == Guid.Empty || e.Data.CustomerId == Guid.Empty ||
            e.OccurredAt == default || e.OccurredAt.Offset != TimeSpan.Zero ||
            e.AggregateVersion < 1 || (e.Data.PreviousState == null) != (e.AggregateVersion == 1))
            throw new InvalidDataException("invalid_envelope");
        if ((e.Data.PreviousState, e.Data.State, e.Data.Action) is not (
            (null, "Booked", "booked") or (null, "Waiting", "walkedIn") or
            ("Booked", "Waiting", "checkedIn") or ("Waiting", "InService", "started") or
            ("InService", "Completed", "completed") or ("Booked" or "Waiting", "Cancelled", "cancelled") or
            ("Booked", "NoShow", "markedNoShow"))) throw new InvalidDataException("invalid_transition");
        return e;
    }
}
