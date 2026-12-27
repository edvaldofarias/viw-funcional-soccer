using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StackExchange.Redis;

namespace Viw.Mvc.Services;

public sealed class PortalCache(IHttpContextAccessor context, ILogger<PortalCache> logger, IPortalStore cache)
{
    private static readonly TimeSpan Expiration = TimeSpan.FromHours(1);
    private sealed class Counts
    {
        public int Hits, Misses, Errors, Bypasses;
    }
    private long retryAfter;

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
                    $"HIT={counts.Hits}; MISS={counts.Misses}; ERROR={counts.Errors}; BYPASS={counts.Bypasses}";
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

        if (Environment.TickCount64 < Volatile.Read(ref retryAfter))
        {
            Interlocked.Increment(ref counts.Bypasses);
            return await fetch();
        }
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri)));
        byte[]? bytes;
        try
        {
            bytes = await cache.GetAsync(key, ct);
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
                var cached = JsonSerializer.Deserialize<T>(bytes, JsonSerializerOptions.Web)
                    ?? throw new JsonException("Entrada de cache nula.");
                Interlocked.Increment(ref counts.Hits);
                return cached;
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
        try
        {
            await cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value, JsonSerializerOptions.Web), Expiration, ct);
        }
        catch (Exception ex) when (IsStoreError(ex, ct))
        {
            Suspend(ex, counts, "SET");
        }
        return value;
    }

    private static bool IsStoreError(Exception ex, CancellationToken ct) =>
        !ct.IsCancellationRequested && ex is RedisException or TimeoutException or HttpRequestException
            or OperationCanceledException or InvalidDataException or JsonException or IOException;

    private void Suspend(Exception ex, Counts counts, string operation)
    {
        Interlocked.Increment(ref counts.Errors);
        Volatile.Write(ref retryAfter, Environment.TickCount64 + 30000);
        logger.LogWarning("Falha em {Provider} {Operation}: {Error}, HTTP {Status}. Cache suspenso por 30 segundos.",
            cache.GetType().Name, operation, ex.GetType().Name, (ex as HttpRequestException)?.StatusCode);
    }
}
