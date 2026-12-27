using System.Net;
using System.Net.Http.Headers;
using Turnora.Queue.Application;

namespace Turnora.Queue.Api;

internal sealed class QueueDirectory(IHttpClientFactory clients, IHttpContextAccessor accessor) : IDirectory
{
    public async Task<HttpResponseMessage> Get(string service, string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(accessor.HttpContext!.Request.Headers.Authorization.ToString());
        using var client = clients.CreateClient(service);
        try
        {
            var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return response;
            var status = response.StatusCode;
            response.Dispose();
            throw status switch {
                HttpStatusCode.NotFound => new IntakeFault(404, "not_found"),
                HttpStatusCode.Unauthorized => new IntakeFault(401, "authentication_failed"),
                HttpStatusCode.Forbidden => new IntakeFault(403, "forbidden"),
                _ => new IntakeFault(503, "directory_unavailable")
            };
        }
        catch (HttpRequestException) { throw new IntakeFault(503, "directory_unavailable"); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IntakeFault(503, "directory_unavailable"); }
    }
    public async Task<Snapshot> Offering(Guid id, CancellationToken ct)
    {
        using var response = await Get("Business", $"/internal/v1/offerings/{id}", ct);
        return await response.Content.ReadFromJsonAsync<Snapshot>(ct) ?? throw new IntakeFault(503, "directory_unavailable");
    }
    public async Task CheckCustomer(Guid id, CancellationToken ct)
    {
        using var response = await Get("Identity", $"/internal/v1/customers/{id}", ct);
    }
}
