using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;

namespace Viw.Mvc.Services;

public sealed class PortalCache(IHttpContextAccessor context, ILogger<PortalCache> logger, IPortalStore cache,
    UpstashStore? https = null) : IDisposable
{
    private static readonly TimeSpan Expiration = TimeSpan.FromHours(1);
    private static readonly TimeSpan LocalExpiration = TimeSpan.FromMinutes(15);
    private readonly MemoryCache memory = new(new MemoryCacheOptions { SizeLimit = 32 * 1024 * 1024 });
    // Mantém o número de travas limitado mesmo com buscas de alta cardinalidade.
    private readonly SemaphoreSlim[] gates = Enumerable.Range(0, 256).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private sealed record Entry<T>(DateTimeOffset ExpiresAt, T Value);
    private sealed class Counts
    {
        public int Local, Redis, Misses, Errors, Bypasses;
        public int Tcp, Https, TcpErrors;
    }
    private long retryAfter;
    private long retryTcpAfter;

    public static Task TrackAsync(HttpContext http, RequestDelegate next)
    {
        if (HttpMethods.IsGet(http.Request.Method) &&
            http.Request.RouteValues["controller"] is "Championships" or "Matches" or "Statistics" or "Versus" or "Wiki")
        {
            var counts = new Counts();
            http.Features.Set(counts);
            http.Response.OnStarting(() =>
            {
                http.Response.Headers["X-Viw-Cache"] =
                    $"HIT={counts.Local + counts.Redis}; MISS={counts.Misses}; ERROR={counts.Errors}; BYPASS={counts.Bypasses}; L1={counts.Local}; L2={counts.Redis}";
                http.Response.Headers["X-Viw-Transport"] =
                    $"TCP={counts.Tcp}; HTTPS={counts.Https}; TCP_ERROR={counts.TcpErrors}";
                return Task.CompletedTask;
            });
        }
        return next(http);
    }

    public async Task<T?> ReadAsync<T>(Uri uri, Func<Task<T?>> fetch, CancellationToken ct) where T : class
    {
        var counts = context.HttpContext?.Features.Get<Counts>();
        if (counts is null ||
            !(uri.AbsolutePath.Contains("/api/v1/championships", StringComparison.Ordinal) ||
              uri.AbsolutePath.Contains("/api/v1/players", StringComparison.Ordinal)))
            return await fetch();

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri));
        var key = Convert.ToHexString(digest);
        if (memory.TryGetValue(key, out byte[]? local) && local is not null)
            return ReadLocal<T>(local, counts);

        var gate = gates[digest[0]];
        await gate.WaitAsync(ct);
        try
        {
            if (memory.TryGetValue(key, out local) && local is not null)
                return ReadLocal<T>(local, counts);
            return await LoadAsync(key, fetch, counts, ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private static T ReadLocal<T>(byte[] bytes, Counts counts) where T : class
    {
        Interlocked.Increment(ref counts.Local);
        return JsonSerializer.Deserialize<Entry<T>>(bytes, JsonSerializerOptions.Web)?.Value
            ?? throw new JsonException("Entrada local inválida.");
    }

    private void Remember(string key, byte[] bytes, DateTimeOffset expiresAt)
    {
        var limit = DateTimeOffset.UtcNow + LocalExpiration;
        memory.Set(key, bytes, new MemoryCacheEntryOptions
        {
            AbsoluteExpiration = expiresAt < limit ? expiresAt : limit,
            Size = bytes.Length + 256L
        });
    }

    private async Task<T?> LoadAsync<T>(string key, Func<Task<T?>> fetch, Counts counts, CancellationToken ct) where T : class
    {
        if (Environment.TickCount64 < Volatile.Read(ref retryAfter))
        {
            Interlocked.Increment(ref counts.Bypasses);
            return await fetch();
        }
        byte[]? bytes;
        try
        {
            bytes = await ExecuteAsync(store => store.GetAsync(key, ct), counts, "GET", ct);
        }
        catch (Exception ex) when (IsStoreError(ex, ct))
        {
            Suspend(ex, counts, "GET");
            return await fetch();
        }
        if (bytes is not null)
        {
            try
            {
                var entry = JsonSerializer.Deserialize<Entry<T>>(bytes, JsonSerializerOptions.Web);
                if (entry?.Value is null) throw new JsonException("Entrada de cache nula.");
                if (entry.ExpiresAt > DateTimeOffset.UtcNow)
                {
                    Remember(key, bytes, entry.ExpiresAt);
                    Interlocked.Increment(ref counts.Redis);
                    return entry.Value;
                }
            }
            catch (JsonException)
            {
                Interlocked.Increment(ref counts.Errors);
                logger.LogWarning("Entrada inválida no cache do portal. Consultando a API.");
            }
        }

        Interlocked.Increment(ref counts.Misses);
        var value = await fetch();
        if (value is null) return null;
        var expiresAt = DateTimeOffset.UtcNow + Expiration;
        bytes = JsonSerializer.SerializeToUtf8Bytes(new Entry<T>(expiresAt, value), JsonSerializerOptions.Web);
        try
        {
            await ExecuteAsync(async store =>
            {
                await store.SetAsync(key, bytes, Expiration, ct);
                return true;
            }, counts, "SET", ct);
            Remember(key, bytes, expiresAt);
        }
        catch (Exception ex) when (IsStoreError(ex, ct))
        {
            Suspend(ex, counts, "SET");
        }
        return value;
    }

    private async Task<TResult> ExecuteAsync<TResult>(Func<IPortalStore, Task<TResult>> execute,
        Counts counts, string operation, CancellationToken ct)
    {
        if (cache != https && (https is null || Environment.TickCount64 >= Volatile.Read(ref retryTcpAfter)))
        {
            try
            {
                var result = await execute(cache);
                Interlocked.Increment(ref counts.Tcp);
                return result;
            }
            catch (Exception ex) when (https is not null && IsStoreError(ex, ct))
            {
                Interlocked.Increment(ref counts.TcpErrors);
                Volatile.Write(ref retryTcpAfter, Environment.TickCount64 + 30000);
                logger.LogWarning("Falha TCP em {Operation}: {Error} ({Reason}). Usando HTTPS por 30 segundos.",
                    operation, ex.GetType().Name, (ex as RedisConnectionException)?.FailureType);
            }
        }
        Interlocked.Increment(ref counts.Https);
        return await execute(https!);
    }

    public void Dispose()
    {
        memory.Dispose();
        foreach (var gate in gates) gate.Dispose();
    }

    private static bool IsStoreError(Exception ex, CancellationToken ct) =>
        !ct.IsCancellationRequested && ex is RedisException or TimeoutException or HttpRequestException
            or OperationCanceledException or InvalidDataException or JsonException or IOException;

    private void Suspend(Exception ex, Counts counts, string operation)
    {
        Interlocked.Increment(ref counts.Errors);
        Volatile.Write(ref retryAfter, Environment.TickCount64 + 30000);
        logger.LogWarning("Falha em {Provider} {Operation}: {Error}, HTTP {Status}. Cache suspenso por 30 segundos.",
            (https ?? cache).GetType().Name, operation, ex.GetType().Name, (ex as HttpRequestException)?.StatusCode);
    }
}
