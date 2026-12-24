using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.WebUtilities;
using Viw.Contracts.Catalog;

namespace Viw.Mvc.Models;

public sealed record SeoMetadata(string Title, string Description, string CanonicalUrl, string ImageUrl,
    bool NoIndex, string Type = "website", string? JsonLd = null);
public sealed record PortalError(int Status, string Title, string Message);
public sealed record HomePage(HomeContent Content, InstagramFeed Feed)
{
    public PlayerDetailResponse[] Legends { get; init; } = [];
    public static int BestFinish(PlayerPodiumResponse? podium) => podium switch
    {
        { Titles: > 0 } => 1,
        { RunnersUp: > 0 } => 2,
        { ThirdPlaces: > 0 } => 3,
        _ => int.MaxValue
    };
    public EditionResponse? LatestCup { get; init; }
    public int PlayerCount { get; init; }
    public HomeSection this[string key] => Content.Sections.First(section => section.Key == key);
    public string Profile => $"https://www.instagram.com/{Uri.EscapeDataString(Content.Instagram)}/";
    public string Contact => string.IsNullOrWhiteSpace(Content.Phone)
        ? "https://wa.me/message/VEKIJIMYIVQEA1"
        : $"https://wa.me/{Uri.EscapeDataString(Content.Phone)}" +
          (string.IsNullOrWhiteSpace(Content.Message) ? "" : $"?text={Uri.EscapeDataString(Content.Message)}");
}
public sealed record CatalogPage(PageResponse<EditionResponse> Editions, int? Year, Pager Pager);
public sealed record CupPage(EditionDetailResponse Edition, CompetitionViewResponse Overview,
    IReadOnlyList<PlayerStatisticsResponse> Scorers, IReadOnlyList<AwardResponse> Awards);
public sealed record FirstPhasePage(EditionDetailResponse Edition, PhaseTableResponse? Phase);
public sealed record StandingsTable(EditionResponse Edition, string Caption, IReadOnlyList<StandingRow> Rows, bool ShowPoints);
public sealed record TeamHighlights(EditionResponse Edition, string Title, IReadOnlyList<StandingRow> Rows, string Metric);
public sealed record EditionPlayerTrigger(EditionResponse Edition, Guid? SourcePlayerId, string Name, Guid? TeamId = null, Guid? FallbackPlayerId = null, bool ShowPhoto = true);
public sealed record TeamsPage(EditionDetailResponse Edition, PageResponse<TeamResponse> Teams, Pager Pager);
public sealed record TeamPage(EditionDetailResponse Edition, TeamDetailResponse Team, PageResponse<RosterPlayerResponse> Players, PageResponse<MatchResponse> Matches, Pager Pager);
public sealed record MatchesPage(EditionDetailResponse Edition, PageResponse<MatchResponse> Matches, IReadOnlyList<TeamResponse> Teams,
    MatchFilters Filters, Pager Pager, IReadOnlyList<MatchStage> Stages, int SelectedStage)
{
    public string StageUrl(MatchStage? stage)
    {
        var query = Filters.Query();
        query["fase"] = stage?.PhaseId.ToString("D");
        query["rodada"] = stage?.RoundId?.ToString("D");
        query["todos"] = stage is null ? "true" : null;
        return QueryHelpers.AddQueryString(Pager.Path, query) + "#calendario";
    }
}
public sealed record MatchStage(Guid PhaseId, Guid? RoundId, string Group, string Name)
{
    public static List<MatchStage> Calendar(EditionDetailResponse edition)
    {
        var stages = new List<MatchStage>();
        foreach (var phase in edition.Phases.OrderBy(p => p.SortOrder).ThenBy(p => p.Id))
        {
            if (stages.Count == 0)
            {
                foreach (var round in edition.Rounds.Where(r => r.PhaseId == phase.Id).OrderBy(r => r.Number))
                    stages.Add(new(phase.Id, round.Id, "Primeira fase", $"Rodada {round.Number}"));
                if (stages.Count == 0) stages.Add(new(phase.Id, null, "Fase", phase.Name));
                continue;
            }
            var name = phase.Name.Trim().ToUpperInvariant() switch
            {
                "REPESCAGEM" => "Repescagem",
                "QUARTAS DE FINAIS" or "4º DE FINAIS" => "Quartas de final",
                "SEMI FINAIS" or "SEMIFINAIS" => "Semifinais",
                "FINAL" or "GRANDE FINAL" => "Final",
                _ => phase.Name
            };
            stages.Add(new(phase.Id, null, "Mata-mata", name));
        }
        return stages;
    }
}
public sealed record MatchPage(EditionDetailResponse Edition, MatchResponse Match, PageResponse<MatchPlayerResponse> Players, Pager Pager);
public sealed record PlayerStatsPage(EditionDetailResponse Edition, PageResponse<PlayerStatisticsResponse> Players, Pager Pager);
public sealed record TeamStatsPage(EditionDetailResponse Edition, PageResponse<TeamStatisticsResponse> Teams, Pager Pager);
public sealed record AwardsPage(EditionDetailResponse Edition, IReadOnlyList<AwardResponse> Awards);
public sealed record WikiPlayersPage(PageResponse<PlayerResponse> Players, IReadOnlyList<EditionResponse> Editions, string? Search, Guid? EditionId, Pager Pager);
public sealed record HistoricalStatisticsPage(string Category, IReadOnlyList<EditionResponse> Editions,
    Guid? EditionId, string? Search, IReadOnlyList<HistoricalStatisticsRow> Rows, string? PhaseFilter = null);
public sealed record HistoricalScorer(string Name, long Goals);
public sealed record HistoricalStatisticsRow(string Name, string Edition, Guid EditionId, string? Url,
    string Details, decimal Value, string Metric, StandingRow? Campaign = null, PlayerDisciplineResponse? Discipline = null,
    string? SearchText = null, bool Partial = false, IReadOnlyList<HistoricalScorer>? Scorers = null, int? FinishedGames = null,
    IReadOnlyList<string>? Editions = null, string? AvatarKind = null, Guid? AvatarId = null, long? Games = null,
    PlayerResultsResponse? Results = null, decimal TieBreak = 0, string? Extra = null, string? Phase = null,
    string? MatchName = null, string? MatchUrl = null, GoalkeeperTotalsResponse? Goalkeeping = null,
    PlayerPodiumResponse? Podium = null);
public sealed record WikiPlayerPage(PlayerDetailResponse Player, PageResponse<PlayerHistoryResponse> History,
    PlayerConnectionsResponse Connections, Pager Pager, PlayerHistoryResponse? CurrentPodium,
    RatingSummary? Ratings, bool LoginEnabled);
public sealed record MatchCard(EditionResponse Edition, MatchResponse Match);
public sealed record Pager(string Path, int Page, int PageSize, int TotalCount, Dictionary<string, string?>? Filters = null)
{
    public int Pages => (int)Math.Max(1, ((long)TotalCount + PageSize - 1) / PageSize);
    public string Url(int page)
    {
        var query = new Dictionary<string, string?>(Filters ?? []);
        if (page > 1) query["page"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return QueryHelpers.AddQueryString(Path, query);
    }
}
public sealed class MatchFilters
{
    public bool Todos { get; set; }
    [Range(1, 100000)] public int Page { get; set; } = 1;
    public Guid? Equipe { get; set; }
    public Guid? Fase { get; set; }
    public Guid? Rodada { get; set; }
    [EnumDataType(typeof(MatchState))] public MatchState? Situacao { get; set; }
    public Dictionary<string, string?> Query() => new() { ["equipe"] = Equipe?.ToString("D"), ["fase"] = Fase?.ToString("D"), ["rodada"] = Rodada?.ToString("D"), ["situacao"] = Situacao?.ToString() };
}
