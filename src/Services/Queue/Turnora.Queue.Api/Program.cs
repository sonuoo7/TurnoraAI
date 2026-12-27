using Turnora.Observability;

namespace Turnora.Queue.Api;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddTurnoraDefaults("Queue");
        var app = builder.Build();
        app.MapTurnoraEndpoints();
        await app.RunAsync();
    }
}
