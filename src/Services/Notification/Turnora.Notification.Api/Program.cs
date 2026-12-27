using Turnora.Observability;

namespace Turnora.Notification.Api;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddTurnoraDefaults("Notification");
        var app = builder.Build();
        app.MapTurnoraEndpoints();
        await app.RunAsync();
    }
}
