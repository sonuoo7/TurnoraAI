namespace Turnora.Queue.Domain;

public sealed record Arrival(string State, Window? Reservation, DateTimeOffset? CheckedInAt, long? Sequence)
{
    public static Arrival Book(Window window) => new("Booked", window, null, null);
    public static Arrival WalkIn(DateTimeOffset now, long sequence) => sequence > 0
        ? new("Waiting", null, now, sequence)
        : throw new ArgumentOutOfRangeException(nameof(sequence));
}
