namespace Turnora.Queue.Domain;

public sealed record Window(DateTimeOffset StartUtc, DateTimeOffset EndUtc);
public sealed record CounterCalendar(TimeZoneInfo Zone, TimeOnly Opens, TimeOnly Closes)
{
    public IEnumerable<Window> Windows(DateOnly date, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);
        if (date < today || date.DayNumber - today.DayNumber >= 7) yield break;
        var closing = date.ToDateTime(Closes);
        for (var start = date.ToDateTime(Opens); start.AddMinutes(30) <= closing; start = start.AddMinutes(30))
        {
            var utc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(start, Zone));
            if (utc > now) yield return new Window(utc, utc.AddMinutes(30));
        }
    }
    public bool Allows(DateTimeOffset start, DateTimeOffset now) =>
        Windows(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(start, Zone).DateTime), now).Any(w => w.StartUtc == start);
}
