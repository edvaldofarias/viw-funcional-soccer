using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace Viw.Mvc.Services;

public interface IPortalStore
{
    Task<byte[]?> GetAsync(string key, CancellationToken ct);
    Task SetAsync(string key, byte[] data, TimeSpan ttl, CancellationToken ct);
}

public sealed class RedisStore(IDistributedCache cache) : IPortalStore
{
    public Task<byte[]?> GetAsync(string key, CancellationToken ct) => cache.GetAsync(key, ct);

    public Task SetAsync(string key, byte[] data, TimeSpan ttl, CancellationToken ct) =>
        cache.SetAsync(key, data, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, ct);
}

public sealed class UpstashStore(IHttpClientFactory clients) : IPortalStore
{
    // IDistributedCache usa hashes Redis; o REST usa strings em um prefixo distinto.
    private const string Prefix = "viw:mvc:v1:rest:";

    public async Task<byte[]?> GetAsync(string key, CancellationToken ct)
    {
        var result = await ExecuteAsync(["GET", Prefix + key], ct);
        return result is null ? null : Encoding.UTF8.GetBytes(result);
    }

    public async Task SetAsync(string key, byte[] data, TimeSpan ttl, CancellationToken ct)
    {
        var seconds = ((int)ttl.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (await ExecuteAsync(["SET", Prefix + key, Encoding.UTF8.GetString(data), "EX", seconds], ct) != "OK")
            throw new InvalidDataException("Upstash não confirmou a gravação.");
    }

    private async Task<string?> ExecuteAsync(string[] command, CancellationToken ct)
    {
        using var client = clients.CreateClient("upstash");
        using var response = await client.PostAsJsonAsync("", command, ct);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("result", out var result) ||
            result.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
            throw new InvalidDataException("Resposta inválida do Upstash.");
        return result.GetString();
    }
}
