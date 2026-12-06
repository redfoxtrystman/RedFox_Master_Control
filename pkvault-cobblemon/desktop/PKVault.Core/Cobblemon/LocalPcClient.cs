using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PKVault.Core.Cobblemon;

/// <summary>Read-only bridge transport; not yet registered in PKVault's dependency injection.</summary>
public sealed class LocalPcClient : IDisposable
{
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 32 * 1024 * 1024 };
    private readonly Uri _endpoint;
    private readonly string _token;
    public LocalPcClient(Uri endpoint, string token)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != "http" || endpoint.Host != "127.0.0.1" || endpoint.AbsolutePath != "/v1/pc" || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
            throw new ArgumentException("Expected the local PC bridge endpoint.", nameof(endpoint));
        if (string.IsNullOrWhiteSpace(token) || token.Length != 43) throw new ArgumentException("Invalid link token.", nameof(token));
        _endpoint = endpoint; _token = token;
    }
    public async Task<JsonElement> ReadPcAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var root = document.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("mode").GetString() != "read-only" || root.GetProperty("boxes").ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Unsupported PC bridge snapshot.");
        return root.Clone();
    }
    public async Task<string> TransferAsync(Guid transaction, string direction, Guid pokemon, int box, int slot)
    {
        if (direction is not ("DEPOSIT" or "WITHDRAW") || box < 0 || slot < 0 || slot >= 30)
            throw new ArgumentException("Invalid transfer");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_endpoint, "/v1/transfer"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        request.Content = new StringContent($"{transaction:D} {direction} {pokemon:D} {box} {slot}");
        using var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<string>(await response.Content.ReadAsStringAsync()) ?? "UNKNOWN";
    }
    public void Dispose() => _http.Dispose();
}
