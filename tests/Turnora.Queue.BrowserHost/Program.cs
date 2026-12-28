using System.Globalization;

namespace Turnora.Queue.BrowserHost;

// Exercise the real HTTP host at the reservation boundary without changing the machine clock.
internal static class Program
{
    private sealed class CounterClock(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }

    public static Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var instant = DateTimeOffset.Parse(builder.Configuration["TestInstant"]!, CultureInfo.InvariantCulture);
        return Api.Program.Run(builder, new CounterClock(instant));
    }
}
