using System.Security.Claims;
using System.Text.Json;
using Viw.Contracts.Catalog;

namespace Viw.Mvc.Services;

public sealed class PlayerRatingsClient(IHttpClientFactory clients, IConfiguration config, ILogger<PlayerRatingsClient> logger)
{
    public bool LoginEnabled => VoterAuthentication.IsConfigured(config) && config["Visits:Key"] is { Length: >= 32 };

    private HttpClient CreateClient(ClaimsPrincipal user)
    {
        var client = clients.CreateClient("visits");
        client.DefaultRequestHeaders.Add("X-Viw-Visits", config["Visits:Key"]);
        if (user.Identity?.IsAuthenticated == true && user.FindFirstValue(ClaimTypes.NameIdentifier) is { } voter)
            client.DefaultRequestHeaders.Add("X-Viw-Voter", voter);
        return client;
    }

    public async Task<RatingSummary?> GetAsync(Guid playerId, ClaimsPrincipal user, CancellationToken ct)
    {
        if (config["Visits:Key"] is not { Length: >= 32 }) return null;
        try
        {
            using var client = CreateClient(user);
            return await client.GetFromJsonAsync<RatingSummary>($"internal/players/{playerId:D}/ratings", ct)
                ?? throw new JsonException("Resumo de avaliações vazio.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Avaliações indisponíveis para {PlayerId}.", playerId);
            return null;
        }
    }

    public async Task SaveAsync(Guid playerId, ClaimsPrincipal user, PlayerScores scores, CancellationToken ct)
    {
        using var client = CreateClient(user);
        using var response = await client.PutAsJsonAsync($"internal/players/{playerId:D}/ratings", scores, ct);
        response.EnsureSuccessStatusCode();
    }
}
