using System.Net.Http.Json;
using System.Text.Json;
namespace Lumos.Tests;
internal static class BrowserTestRequests
{
    internal static async Task<HttpResponseMessage> PostBrowserLoginAsync<T>(this HttpClient client, string path, T body, CancellationToken ct)
    {
        using var pre = await client.GetAsync("/api/browser/antiforgery", ct);
        string? token = null;
        if (pre.IsSuccessStatusCode) token = (await pre.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("preAuthToken").GetString();
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (token is not null) request.Headers.Add("X-Pre-Auth-Token", token);
        return await client.SendAsync(request, ct);
    }
}
