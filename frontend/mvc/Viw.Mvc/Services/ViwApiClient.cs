using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Viw.Contracts.Catalog;

namespace Viw.Mvc.Services;

public sealed class ViwApiClient(HttpClient http, PortalCache? cache = null)
{
    private const int CardPageSize = 24;
    public async Task<string?[]> MediaLinksAsync(MediaReference[] items, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("api/media/links", items, ct);
        response.EnsureSuccessStatusCode();
        var links = await response.Content.ReadFromJsonAsync<string?[]>(ct);
        if (links?.Length != items.Length || links.Any(link => link != null &&
            (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https")))
            throw new InvalidDataException("Resposta inválida de links de mídia.");
        return links;
    }
    public Task<HomeContent?> HomeAsync(CancellationToken ct) => ReadAsync<HomeContent>("api/v1/home", ct);
    public async Task<byte[]?> HomePhotoAsync(Guid id, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/home/photos/{id}");
        request.Headers.Accept.ParseAdd("image/jpeg");
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "image/jpeg", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Formato de foto inválido.");
        return await response.Content.ReadAsByteArrayAsync(ct);
    }
    private static string PathFor(string slug) => "api/v1/championships/" + Uri.EscapeDataString(slug);
    private Task<T?> ReadAsync<T>(string path, CancellationToken ct) where T : class =>
        cache is null ? FetchAsync<T>(path, ct) :
            cache.ReadAsync(new Uri(http.BaseAddress!, path), () => FetchAsync<T>(path, ct), ct);

    private async Task<T?> FetchAsync<T>(string path, CancellationToken ct) where T : class
    {
        using var response = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new InvalidDataException("Contrato de resposta vazio.");
    }
    private Task<PageResponse<T>?> PageAsync<T>(string path, int page, CancellationToken ct, Dictionary<string, string?>? filters = null, int size = 20)
    {
        var query = filters ?? [];
        query["page"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture);
        query["pageSize"] = size.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ReadAsync<PageResponse<T>>(QueryHelpers.AddQueryString(path, query), ct);
    }
    public Task<PageResponse<EditionResponse>?> EditionsAsync(int page, int? year, CancellationToken ct, int size = CardPageSize) =>
        PageAsync<EditionResponse>("api/v1/championships", page, ct, new() { ["year"] = year?.ToString() }, size);
    public Task<EditionDetailResponse?> EditionAsync(string slug, CancellationToken ct) => ReadAsync<EditionDetailResponse>(PathFor(slug), ct);
    public Task<PageResponse<TeamResponse>?> TeamsAsync(string slug, int page, CancellationToken ct, int size = CardPageSize) => PageAsync<TeamResponse>(PathFor(slug) + "/teams", page, ct, size: size);
    public Task<TeamDetailResponse?> TeamAsync(string slug, Guid id, CancellationToken ct) => ReadAsync<TeamDetailResponse>($"{PathFor(slug)}/teams/{id:D}", ct);
    public Task<PageResponse<RosterPlayerResponse>?> RosterAsync(string slug, Guid id, int page, CancellationToken ct) => PageAsync<RosterPlayerResponse>($"{PathFor(slug)}/teams/{id:D}/players", page, ct);
    public Task<EditionPlayerResponse?> EditionPlayerAsync(string slug, Guid? teamId, Guid sourcePlayerId, CancellationToken ct) =>
        ReadAsync<EditionPlayerResponse>(teamId is { } team
            ? $"{PathFor(slug)}/teams/{team:D}/players/{sourcePlayerId:D}"
            : $"{PathFor(slug)}/players/{sourcePlayerId:D}", ct);
    public Task<PageResponse<MatchResponse>?> MatchesAsync(string slug, int page, CancellationToken ct, Guid? team = null, Guid? phase = null, Guid? round = null, MatchState? status = null, int size = CardPageSize) =>
        PageAsync<MatchResponse>(PathFor(slug) + "/matches", page, ct, new() { ["teamId"] = team?.ToString("D"), ["phaseId"] = phase?.ToString("D"), ["roundId"] = round?.ToString("D"), ["status"] = status?.ToString() }, size);
    public Task<MatchResponse?> MatchAsync(string slug, Guid id, CancellationToken ct) => ReadAsync<MatchResponse>($"{PathFor(slug)}/matches/{id:D}", ct);
    public Task<PageResponse<MatchPlayerResponse>?> MatchPlayersAsync(string slug, Guid id, int page, CancellationToken ct, int size = 20) => PageAsync<MatchPlayerResponse>($"{PathFor(slug)}/matches/{id:D}/players", page, ct, size: size);
    public Task<PageResponse<PlayerStatisticsResponse>?> PlayerStatsAsync(string slug, int page, CancellationToken ct) => PageAsync<PlayerStatisticsResponse>(PathFor(slug) + "/statistics/players", page, ct);
    public Task<PageResponse<TeamStatisticsResponse>?> TeamStatsAsync(string slug, int page, CancellationToken ct) => PageAsync<TeamStatisticsResponse>(PathFor(slug) + "/statistics/teams", page, ct);
    public Task<PageResponse<AwardResponse>?> AwardsAsync(string slug, int page, CancellationToken ct) => PageAsync<AwardResponse>(PathFor(slug) + "/awards", page, ct);
    public Task<PageResponse<PlayerResponse>?> PlayersAsync(int page, string? search, Guid? edition, CancellationToken ct, int size = CardPageSize) =>
        PageAsync<PlayerResponse>("api/v1/players", page, ct, new() { ["search"] = search, ["editionId"] = edition?.ToString("D") }, size);
    public Task<PageResponse<PlayerResponse>?> LegendsAsync(int page, CancellationToken ct) =>
        PageAsync<PlayerResponse>("api/v1/players", page, ct, new() { ["legendsOnly"] = "true" }, 100);
    public Task<PlayerResponse?> PlayerByIdAsync(Guid id, CancellationToken ct) => ReadAsync<PlayerResponse>($"api/v1/players/by-id/{id:D}", ct);
    public Task<PlayerDetailResponse?> PlayerAsync(string slug, CancellationToken ct) => ReadAsync<PlayerDetailResponse>("api/v1/players/" + Uri.EscapeDataString(slug), ct);
    public Task<PlayerConnectionsResponse?> PlayerConnectionsAsync(string slug, CancellationToken ct) =>
        ReadAsync<PlayerConnectionsResponse>("api/v1/players/" + Uri.EscapeDataString(slug) + "/connections", ct);
    public Task<DreamTeamResponse?> DreamTeamAsync(CancellationToken ct) =>
        ReadAsync<DreamTeamResponse>("api/v1/players/rankings/dream-team", ct);
    public Task<RaioXVisibility?> RaioXVisibilityAsync(CancellationToken ct) =>
        ReadAsync<RaioXVisibility>("api/v1/raio-x/visibility", ct);
    public Task<RaioXRankingResponse?> RaioXRankingAsync(CancellationToken ct) =>
        ReadAsync<RaioXRankingResponse>("api/v1/raio-x", ct);
    public Task<RaioXProfileResponse?> RaioXProfileAsync(Guid id, bool sourceRegistration, CancellationToken ct) =>
        ReadAsync<RaioXProfileResponse>($"api/v1/raio-x/{(sourceRegistration ? "registrations" : "players")}/{id:D}", ct);
    public Task<PageResponse<PlayerPodiumRankingResponse>?> PlayerPodiumsAsync(int page, Guid? edition, CancellationToken ct) =>
        PageAsync<PlayerPodiumRankingResponse>("api/v1/players/rankings/podium", page, ct, new() { ["editionId"] = edition?.ToString("D") }, 100);
    public Task<PageResponse<PlayerResultsRankingResponse>?> PlayerResultsAsync(int page, Guid? edition, PlayerResultsPhase? phase,
        bool includeStreaks, CancellationToken ct) =>
        PageAsync<PlayerResultsRankingResponse>("api/v1/players/results", page, ct,
            new() { ["editionId"] = edition?.ToString("D"), ["phase"] = phase?.ToString(),
                ["includeStreaks"] = includeStreaks ? "true" : null }, 100);
    public Task<PageResponse<GoalkeeperRankingResponse>?> GoalkeepersAsync(int page, Guid? edition, CancellationToken ct) =>
        PageAsync<GoalkeeperRankingResponse>("api/v1/players/goalkeepers", page, ct, new() { ["editionId"] = edition?.ToString("D") }, 100);
    public Task<PageResponse<PlayerHistoryResponse>?> HistoryAsync(string slug, int page, CancellationToken ct) => PageAsync<PlayerHistoryResponse>("api/v1/players/" + Uri.EscapeDataString(slug) + "/history", page, ct);

    public Task<CompetitionViewResponse?> CompetitionViewAsync(string slug,CancellationToken ct) => ReadAsync<CompetitionViewResponse>(PathFor(slug)+"/overview",ct);

    public static T Required<T>(T? result) where T : class => result ?? throw new InvalidDataException("Recurso da API indisponível.");

    public static async Task<PageResponse<T>> CollectTableAsync<T>(Func<int, Task<PageResponse<T>?>> load)
    {
        var items = await CollectAsync(load);
        return new(items, 1, Math.Max(1, items.Count), items.Count);
    }

    public static async Task<IReadOnlyList<T>> CollectAsync<T>(Func<int, Task<PageResponse<T>?>> load)
    {
        var items = new List<T>();
        for (var page = 1; page <= 100000; page++)
        {
            var result = Required(await load(page));
            if (result.Page != page || result.PageSize is < 1 or > 100 || result.TotalCount < 0 || result.Items.Count > result.PageSize)
                throw new InvalidDataException("Paginação inválida na API.");
            items.AddRange(result.Items);
            if (items.Count > 49000) throw new InvalidDataException("Limite de URLs por sitemap atingido.");
            if ((long)page * result.PageSize >= result.TotalCount) return items;
            if (result.Items.Count == 0) throw new InvalidDataException("Página intermediária vazia na API.");
        }
        throw new InvalidDataException("Limite de páginas atingido.");
    }
}
