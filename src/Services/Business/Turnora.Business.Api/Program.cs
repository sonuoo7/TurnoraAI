using Turnora.Observability;

namespace Turnora.Business.Api;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddTurnoraDefaults("Business");
        builder.AddCatalog();
        var app = builder.Build();
        await app.InitializeCatalog();
        app.UseRequestLog();
        app.UseCatalogErrors();
        app.MapTurnoraEndpoints();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapCatalog();
        await app.RunAsync();
    }
}
