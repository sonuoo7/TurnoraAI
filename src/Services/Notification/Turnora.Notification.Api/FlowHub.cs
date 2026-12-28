using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Turnora.Contracts;

namespace Turnora.Notification.Api;

[Authorize]
public sealed class FlowHub : Hub
{
    internal static string Staff(Guid tenant) => $"staff:{tenant:D}";
    internal static string Customers(Guid tenant) => $"customers:{tenant:D}";
    internal static string Recipient(Guid tenant, Guid subject) => $"visit:{tenant:D}:{subject:D}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User!;
        var tenant = Guid.Parse(user.FindFirstValue("business_id")!);
        if (user.IsInRole("Customer"))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, Customers(tenant), Context.ConnectionAborted);
            await Groups.AddToGroupAsync(Context.ConnectionId, Recipient(tenant, Guid.Parse(user.FindFirstValue("sub")!)), Context.ConnectionAborted);
        }
        else await Groups.AddToGroupAsync(Context.ConnectionId, Staff(tenant), Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }
}

public sealed class FlowHints(IHubContext<FlowHub> hub)
{
    public Task Send(VisitChanged e, CancellationToken ct) => Task.WhenAll(
        hub.Clients.Group(FlowHub.Staff(e.BusinessId)).SendAsync("flowChanged", new { }, ct),
        hub.Clients.Group(FlowHub.Customers(e.BusinessId)).SendAsync("queueChanged", new { }, ct),
        hub.Clients.Group(FlowHub.Recipient(e.BusinessId, e.Data.CustomerId))
            .SendAsync("visitChanged", new { visitId = e.AggregateId, version = e.AggregateVersion }, ct));
}
