using System.Text;
using System.Text.Json;
using StackExchange.Redis;

namespace Viw.Mvc.Services;

public interface IPortalStore
{
    // Preserva as entradas JSON já gravadas por HTTPS ao alternar o transporte.
    const string Prefix = "viw:mvc:v2:rest:";
    Task<byte[]?> GetAsync(string key, CancellationToken ct);
    Task SetAsync(string key, byte[] data, TimeSpan ttl, CancellationToken ct);
}

public sealed class RedisStore(ConfigurationOptions options) : IPortalStore, IAsyncDisposable
{
    private readonly object sync = new();
    private Task<ConnectionMultiplexer>? connection;

    private async Task<IDatabase> DatabaseAsync(CancellationToken ct)
    {
        Task<ConnectionMultiplexer> pending;
        lock (sync)
        {
            if (connection is null or { IsFaulted: true } or { IsCanceled: true })
                connection = ConnectionMultiplexer.ConnectAsync(options);
            pending = connection;
        }
        return (await pending.WaitAsync(ct)).GetDatabase();
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken ct)
    {
        var db = await DatabaseAsync(ct);
        return (byte[]?)await db.StringGetAsync(IPortalStore.Prefix + key).WaitAsync(ct);
    }

    public async Task SetAsync(string key, byte[] data, TimeSpan ttl, CancellationToken ct)
    {
        var db = await DatabaseAsync(ct);
        if (!await db.StringSetAsync(IPortalStore.Prefix + key, data, ttl).WaitAsync(ct))
            throw new InvalidDataException("Redis não confirmou a gravação.");
    }

    public async ValueTask DisposeAsync()
    {
        if (connection is not null)
        {
            await ((Task)connection).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (connection.IsCompletedSuccessfully) await (await connection).DisposeAsync();
        }
    }
}

public sealed class UpstashStore(IHttpClientFactory clients) : IPortalStore
{
    public async Task<byte[]?> GetAsync(string key, CancellationToken ct)
    {
        var result = await ExecuteAsync(["GET", IPortalStore.Prefix + key], ct);
        return result is null ? null : Encoding.UTF8.GetBytes(result);
    }

    public async Task SetAsync(string key, byte[] data, TimeSpan ttl, CancellationToken ct)
    {
        var seconds = ((int)ttl.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (await ExecuteAsync(["SET", IPortalStore.Prefix + key, Encoding.UTF8.GetString(data), "EX", seconds], ct) != "OK")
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
