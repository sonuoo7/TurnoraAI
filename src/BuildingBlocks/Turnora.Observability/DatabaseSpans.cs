using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;

namespace Turnora.Observability;

// EF emits paired command events for both sync and async SQLite calls. Subscribe only
// to their lifecycle; never inspect DbCommand text, parameters or connection strings.
internal sealed class DatabaseSpans : IHostedService, IObserver<DiagnosticListener>, IObserver<KeyValuePair<string,object?>>
{
    private readonly ConcurrentDictionary<Guid, Activity> active = new();
    private readonly ConcurrentBag<IDisposable> subscriptions = [];

    public Task StartAsync(CancellationToken ct)
    {
        subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        return Task.CompletedTask;
    }
    public Task StopAsync(CancellationToken ct)
    {
        foreach (var subscription in subscriptions) subscription.Dispose();
        foreach (var span in active.Values) span.Dispose();
        return Task.CompletedTask;
    }
    public void OnNext(DiagnosticListener listener)
    {
        if (listener.Name == "Microsoft.EntityFrameworkCore")
            subscriptions.Add(listener.Subscribe(this, key => key.StartsWith("Microsoft.EntityFrameworkCore.Database.Command.",StringComparison.Ordinal)));
    }
    public void OnNext(KeyValuePair<string,object?> message)
    {
        if (message.Value is not CommandEventData command) return;
        if (message.Key == RelationalEventId.CommandExecuting.Name)
        {
            if (Activity.Current == null) return;
            var span = Telemetry.Spans.StartActivity("sqlite.command",ActivityKind.Client);
            if (span != null) active[command.CommandId] = span.SetTag("db.system.name","sqlite");
        }
        else if ((message.Key == RelationalEventId.CommandExecuted.Name || message.Key == RelationalEventId.CommandError.Name ||
            message.Key == RelationalEventId.CommandCanceled.Name) && active.TryRemove(command.CommandId,out var span))
        {
            if (message.Key != RelationalEventId.CommandExecuted.Name) span.SetStatus(ActivityStatusCode.Error);
            span.Stop();
        }
    }
    public void OnCompleted() { }
    public void OnError(Exception error) { }
}
