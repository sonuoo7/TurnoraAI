using Turnora.Observability;

namespace Turnora.Intelligence.Api;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddTurnoraDefaults("Intelligence");
        var app = builder.Build();
        app.MapTurnoraEndpoints();
        await app.RunAsync();
    }
}
