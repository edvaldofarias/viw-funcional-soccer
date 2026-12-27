using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

namespace Viw.Mvc.Services;

public sealed class PortalCache(IHttpContextAccessor context, ILogger<PortalCache> logger, IDistributedCache cache)
{
    private static readonly DistributedCacheEntryOptions Expiration = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
    };
    private long retryAfter;

    public async Task<T?> ReadAsync<T>(Uri uri, Func<Task<T?>> fetch, CancellationToken ct) where T : class
    {
        var request = context.HttpContext?.Request;
        if (Environment.TickCount64 < Volatile.Read(ref retryAfter) ||
            request is null || !HttpMethods.IsGet(request.Method) ||
            request.RouteValues["controller"] is not ("Championships" or "Matches" or "Statistics" or "Versus" or "Wiki") ||
            !(uri.AbsolutePath.Contains("/api/v1/championships", StringComparison.Ordinal) ||
              uri.AbsolutePath.Contains("/api/v1/players", StringComparison.Ordinal)))
            return await fetch();

        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri)));
        try
        {
            if (await cache.GetAsync(key, ct) is { } bytes)
                return JsonSerializer.Deserialize<T>(bytes, JsonSerializerOptions.Web)
                    ?? throw new JsonException("Entrada de cache nula.");
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Entrada inválida no cache do portal. Consultando a API.");
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            Suspend(ex);
            return await fetch();
        }

        var value = await fetch();
        if (value is null) return null;
        try
        {
            await cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value, JsonSerializerOptions.Web), Expiration, ct);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            Suspend(ex);
        }
        return value;
    }

    private void Suspend(Exception ex)
    {
        Volatile.Write(ref retryAfter, Environment.TickCount64 + 30000);
        logger.LogWarning(ex, "Redis indisponível. Cache do portal suspenso por 30 segundos.");
    }
}
