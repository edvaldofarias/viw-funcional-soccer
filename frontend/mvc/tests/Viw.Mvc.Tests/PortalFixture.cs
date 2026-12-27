using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Viw.Contracts.Catalog;
using Viw.Mvc.Services;

namespace Viw.Mvc.Tests;

internal sealed class PortalFixture : WebApplicationFactory<Program>
{
    public FixtureApi Api { get; } = new();
    public FixtureInstagram Instagram { get; } = new();
    public string? InstagramToken { get; set; }
    public bool Indexing { get; set; } = true;
    public bool UseR2 { get; init; }
    public bool UseCache { get; init; }
    public HttpMessageHandler? Upstash { get; init; }
    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Development")
        .UseSetting("UPSTASH_REDIS_REST_URL", Upstash is null ? "" : "https://test.upstash.io")
        .UseSetting("UPSTASH_REDIS_REST_TOKEN", Upstash is null ? "" : "test-token")
        .UseSetting("ConnectionStrings:Redis", "")
        .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ViwApi:BaseUrl"] = "http://api.test/",
            ["Media:Driver"] = UseR2 ? "R2" : "Local",
            ["Site:PublicBaseUrl"] = "https://viw.test/",
            ["Site:EnableIndexing"] = Indexing.ToString(),
            ["Instagram:AccessToken"] = InstagramToken
        })).ConfigureServices(services =>
        {
            if (Upstash is not null)
                services.AddHttpClient("upstash").ConfigurePrimaryHttpMessageHandler(() => Upstash);
            if (UseCache)
            {
                services.AddDistributedMemoryCache();
                services.AddSingleton<IPortalStore, RedisStore>();
                services.AddSingleton<PortalCache>();
            }
            services.AddHttpClient<ViwApiClient>().ConfigurePrimaryHttpMessageHandler(() => Api);
            services.AddHttpClient("visits").ConfigurePrimaryHttpMessageHandler(() => Api);
            services.AddHttpClient<InstagramFeedService>().ConfigurePrimaryHttpMessageHandler(() => Instagram);
        });
}

internal sealed class FixtureApi : HttpMessageHandler
{
    public static readonly Guid EditionId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid HomeId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    public static readonly Guid AwayId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    public static readonly Guid PlayerId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    public static readonly Guid MatchId = Guid.Parse("40000000-0000-0000-0000-000000000001");
    public static readonly Guid FutureId = Guid.Parse("40000000-0000-0000-0000-000000000002");
    public static readonly Guid PhaseId = Guid.Parse("50000000-0000-0000-0000-000000000001");
    public static readonly Guid RoundId = Guid.Parse("60000000-0000-0000-0000-000000000001");
    public const string Slug = "copa-de-teste-2026";
    public static readonly Guid PreviousEditionId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public const string PreviousSlug = "copa-anterior-2025";
    public bool Archived { get; set; }
    public bool MissingAward { get; set; }
    public bool Fail { get; set; }
    public bool Malformed { get; set; }
    public bool Empty { get; set; }
    public HomeContent HomePage { get; set; } = HomeContent.Default;
    public byte[]? HomePhoto { get; set; }
    public CompetitionViewResponse? Overview { get; set; }
    public PlayerTotalsResponse? RosterStatistics { get; set; } = new(4, 2, 1, 3, 0, 0);
    public PlayerDisciplineResponse? RosterDiscipline { get; set; } = new(5, 2);
    public DateTimeOffset? RosterObservedUntil { get; set; }
    public bool MissingEditionPlayer { get; set; }
    public string? EditionPlayerWikiSlug { get; set; }
    public bool EditionPlayerWithoutTeam { get; set; }
    public AwardResponse[] EditionPlayerAwards { get; set; } = [];
    public AwardResponse[]? EditionAwards { get; set; }
    public string PlayerName { get; set; } = "Léo Reis";
    public PlayerTotalsResponse PlayerStats { get; set; } = new(0, 1, 0, 0, 1, 1);
    public PlayerTotalsResponse EditionPlayerStatistics { get; set; } = new(0, 1, 0, 0, 1, 1);
    public RosterPlayerResponse[]? RosterPlayers { get; set; }
    public RosterPlayerResponse[]? AwayRosterPlayers { get; set; }
    public Dictionary<Guid, RosterPlayerResponse[]> PreviousRosters { get; } = [];
    public MatchPlayerResponse[]? MatchPlayers { get; set; }
    public MatchResponse[]? MatchRows { get; set; }
    public MatchResponse[]? PreviousEditionMatchRows { get; set; }
    public CompetitionViewResponse? PreviousEditionOverview { get; set; }
    public Dictionary<Guid, MatchPlayerResponse[]>? MatchPlayersByMatch { get; set; }
    public PlayerStatisticsResponse[]? PlayerStatisticsRows { get; set; }
    public PlayerStatisticsResponse[]? PreviousEditionPlayerStatisticsRows { get; set; }
    public TeamStatisticsResponse[]? TeamStatisticsRows { get; set; }
    public PlayerHistoryResponse[]? PlayerHistory { get; set; }
    public PlayerResponse[]? PlayerList { get; set; }
    public PlayerResultsRankingResponse[] PlayerResultsRows { get; set; } = [];
    public PlayerPodiumRankingResponse[] PlayerPodiumRows { get; set; } = [];
    public GoalkeeperRankingResponse[] GoalkeeperRows { get; set; } = [];
    public RaioXRankingResponse RaioXRanking { get; set; } = new([], []);
    public Dictionary<string, RaioXProfileResponse> RaioXProfiles { get; } = [];
    public Dictionary<string, PlayerDetailResponse>? PlayerDetails { get; set; }
    public Dictionary<string, PlayerHistoryResponse[]>? PlayerHistories { get; set; }
    public PlayerRecordsResponse? PlayerRecords { get; set; }
    public PlayerConnectionsResponse? PlayerConnections { get; set; } = new([], [], [], []);
    public PlayerAwardResponse[] PlayerAwards { get; set; } = [];
    public PlayerResultsResponse? PlayerResults { get; set; } = new(0, 0, 0, 0);
    public PlayerPodiumResponse? PlayerPodium { get; set; } = new(0, 0, 0);
    public GoalkeeperTotalsResponse? PlayerGoalkeeping { get; set; }
    public int? CupsPlayed { get; set; } = 1;
    public ConcurrentBag<string> Requests { get; } = [];
    public string?[]? MediaLinks { get; set; }
    private EditionResponse Edition => new(EditionId, Guid.Empty, Slug, "Copa de Teste", 2026, 2, Archived ? "Archived" : "Active", "America/Sao_Paulo", null, null);
    private static TeamResponse Home => new(HomeId, "Aurora", null);
    private static TeamResponse Away => new(AwayId, "Estrela", null);
    private PlayerResponse Player => new(PlayerId, "leo-reis", PlayerName, null);
    private static PlayerTotalsResponse Stats => new(0, 1, 0, 0, 1, 1);
    private static MatchResponse Game => new(MatchId, EditionId, PhaseId, RoundId, Home, Away,
        new DateTimeOffset(2026, 11, 1, 17, 0, 0, TimeSpan.Zero), "Arena de Testes", "Grupo A", "Finished", 0, 0, 1);
    private static MatchResponse Future => new(FutureId, EditionId, PhaseId, RoundId, Home, null, null, null, "Final", "Scheduled", null, null, 1);
    private EditionDetailResponse Detail => new(Edition, 2, 2, [new PhaseResponse(PhaseId, "Fase de grupos", 1)], [new RoundResponse(RoundId, PhaseId, "Rodada 1", 1)]);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!.PathAndQuery);
        if (Fail) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        if (Malformed) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("invalid-json") });
        var path = request.RequestUri.AbsolutePath;
        if (request.Method == HttpMethod.Post && path == "/api/media/links")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(MediaLinks) });
        if (request.Method == HttpMethod.Post && path == $"/internal/wiki-reports/{PlayerId:D}")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        var query = QueryHelpers.ParseQuery(request.RequestUri.Query);
        var page = query.TryGetValue("page", out var p) ? int.Parse(p.ToString()) : 1;
        var size = query.TryGetValue("pageSize", out var s) ? int.Parse(s.ToString()) : 20;
        HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
        HttpResponseMessage Paged<T>(IEnumerable<T> values)
        {
            var all = Empty ? [] : values.ToArray();
            return Json(new PageResponse<T>(all.Skip((page - 1) * size).Take(size).ToArray(), page, size, all.Length));
        }
        var root = "/api/v1/championships/" + Slug;
        HttpResponseMessage response;
        if (path == "/api/v1/home") response = Json(HomePage);
        else if (path == "/api/v1/raio-x/visibility") response = Json(new RaioXVisibility(HomePage.RaioXEnabled));
        else if (!HomePage.RaioXEnabled && path.StartsWith("/api/v1/raio-x", StringComparison.Ordinal))
            response = new(HttpStatusCode.NotFound);
        else if (path == "/api/v1/raio-x") response = Json(RaioXRanking);
        else if (RaioXProfiles.TryGetValue(path, out var profile)) response = Json(profile);
        else if (path.StartsWith("/api/v1/home/photos/") && HomePhoto is not null)
        {
            response = new(HttpStatusCode.OK) { Content = new ByteArrayContent(HomePhoto) };
            response.Content.Headers.ContentType = new("image/jpeg");
        }
        else if (path == "/api/v1/championships")
        {
            var editions = PreviousEditionPlayerStatisticsRows is null && PreviousEditionMatchRows is null ? new[] { Edition } :
                [Edition, Edition with { Id = PreviousEditionId, Slug = PreviousSlug, Name = "Copa Anterior", Year = 2025 }];
            response = Paged(query.TryGetValue("year", out var year) ? editions.Where(x => x.Year.ToString() == year) : editions);
        }
        else if (PreviousEditionPlayerStatisticsRows is not null && path == "/api/v1/championships/" + PreviousSlug + "/statistics/players")
            response = Paged(PreviousEditionPlayerStatisticsRows);
        else if (PreviousEditionPlayerStatisticsRows is not null && path == "/api/v1/championships/" + PreviousSlug + "/teams")
            response = Paged(Array.Empty<TeamResponse>());
        else if (PreviousRosters.FirstOrDefault(x => path == $"/api/v1/championships/{PreviousSlug}/teams/{x.Key:D}/players") is { Value: not null } roster)
            response = Paged(roster.Value);
        else if (PreviousEditionMatchRows is not null && path == "/api/v1/championships/" + PreviousSlug + "/overview")
            response = Json(PreviousEditionOverview ?? new CompetitionViewResponse([], []));
        else if (PreviousEditionMatchRows is not null && path == "/api/v1/championships/" + PreviousSlug + "/matches")
            response = Paged(query.TryGetValue("status", out var previousStatus)
                ? PreviousEditionMatchRows.Where(x => x.Status == previousStatus) : PreviousEditionMatchRows);
        else if (MatchPlayersByMatch is not null && path.EndsWith("/players", StringComparison.Ordinal) &&
            path.Contains("/matches/", StringComparison.Ordinal) &&
            Guid.TryParse(path.Split('/')[^2], out var matchId) &&
            MatchPlayersByMatch.TryGetValue(matchId, out var matchPlayers))
            response = Paged(matchPlayers);
        else if (path == root) response = Json(Detail);
        else if (path == root + "/overview") response = Json(Overview ?? new CompetitionViewResponse([new PhaseTableResponse(new PhaseResponse(PhaseId, "Primeira fase", 1), [Game, Future], [new StandingRow(Home, 1, 1, 1, 0, 1, 0, 0, 0), new StandingRow(Away, 1, 1, 1, 0, 1, 0, 0, 0)], [])], [new StandingRow(Home, 1, null, 1, 0, 1, 0, 0, 0), new StandingRow(Away, 1, null, 1, 0, 1, 0, 0, 0)]));
        else if (path == root + "/teams") response = Paged(new[] { Home, Away });
        else if (path == root + "/teams/" + HomeId.ToString("D")) response = Json(new TeamDetailResponse(Home, [new CoachResponse(Guid.NewGuid(), "tecnico", "Técnico da Equipe", null, DateTimeOffset.UtcNow, null)]));
        else if (path == root + "/teams/" + HomeId.ToString("D") + "/players") response = Paged(RosterPlayers ?? new[] { new RosterPlayerResponse(Player, "Reis", "9", "Atacante", DateTimeOffset.UtcNow, RosterObservedUntil, RosterStatistics, RosterDiscipline) });
        else if (path == root + "/teams/" + AwayId.ToString("D") + "/players") response = Paged(AwayRosterPlayers ?? []);
        else if ((path == root + "/teams/" + HomeId.ToString("D") + "/players/" + PlayerId.ToString("D") ||
                  path == root + "/players/" + PlayerId.ToString("D")) && !MissingEditionPlayer)
            response = Json(new EditionPlayerResponse(Edition,EditionPlayerWithoutTeam ? null : Home,Player with {Slug=""},"9","Atacante",
                new(4,5,2,3,1,1),new(3,2,1,0),2,Archived?1:null,EditionPlayerAwards,EditionPlayerWikiSlug));
        else if (path == root + "/matches")
        {
            var matches = MatchRows ?? [Game, Future];
            response = Paged(query.TryGetValue("status", out var status) ? matches.Where(x => x.Status == status) : matches);
        }
        else if (path == root + "/matches/" + MatchId.ToString("D")) response = Json(Game);
        else if (path == root + "/matches/" + FutureId.ToString("D")) response = Json(Future);
        else if (path == root + "/matches/" + MatchId.ToString("D") + "/players") response = Paged(MatchPlayers ?? new[] { new MatchPlayerResponse(PlayerId, PlayerName, HomeId, 0, 1, 0, null, false) });
        else if (path == root + "/matches/" + FutureId.ToString("D") + "/players") response = Paged(Array.Empty<MatchPlayerResponse>());
        else if (path == root + "/statistics/players") response = Paged(PlayerStatisticsRows ?? new[] { new PlayerStatisticsResponse(Player, EditionPlayerStatistics) });
        else if (path == root + "/statistics/teams") response = Paged(TeamStatisticsRows ?? new[] { new TeamStatisticsResponse(Home, 1, 0, 1, 0, 0, 0), new TeamStatisticsResponse(Away, 1, 0, 1, 0, 0, 0) });
        else if (path == root + "/awards" && MissingAward) response = Paged(Array.Empty<AwardResponse>());
        else if (path == root + "/awards") response = Paged(EditionAwards ?? new[] { new AwardResponse(Guid.NewGuid(), "ballon-dor", "Ballon d’Or", "Championship", null, null, PlayerId, PlayerName, null, null, null, DateTimeOffset.UtcNow) });
        else if (path == "/api/v1/players/rankings/dream-team")
            response = Json(new DreamTeamResponse(new(2, -1, -3, 3, 6, 20, 12, 6, 5),
                [[new(Player, true, 2, 1, 0, 1, 1, new(1, 0, 0), 1, 37)], [], []]));
        else if (path == "/api/v1/players/rankings/podium")
            response = Paged(query.TryGetValue("editionId", out var podiumCup)
                ? PlayerPodiumRows.Where(x => x.Editions.Any(edition => edition.Id.ToString("D") == podiumCup)) : PlayerPodiumRows);
        else if (path == "/api/v1/players/results")
            response = Paged(query.TryGetValue("editionId", out var cup)
                ? PlayerResultsRows.Where(x => x.Editions.Any(edition => edition.Id.ToString("D") == cup)) : PlayerResultsRows);
        else if (path == "/api/v1/players/goalkeepers")
            response = Paged(query.TryGetValue("editionId", out var goalkeeperCup)
                ? GoalkeeperRows.Where(x => x.Statistics.Editions.Any(edition => edition.Id.ToString("D") == goalkeeperCup)) : GoalkeeperRows);
        else if (path == "/api/v1/players") response = Paged(PlayerList ?? new[] { Player });
        else if (path.StartsWith("/api/v1/players/", StringComparison.Ordinal) && path.EndsWith("/connections", StringComparison.Ordinal))
            response = PlayerConnections is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : Json(PlayerConnections);
        else if (PlayerDetails?.FirstOrDefault(x => path == "/api/v1/players/" + x.Key) is { Value: not null } detail) response = Json(detail.Value);
        else if (PlayerHistories?.FirstOrDefault(x => path == "/api/v1/players/" + x.Key + "/history") is { Value: not null } history) response = Paged(history.Value);
        else if (path == "/api/v1/players/leo-reis") response = Json(new PlayerDetailResponse(Player, PlayerStats,
            Records: PlayerRecords, Awards: PlayerAwards, Results: PlayerResults, CupsPlayed: CupsPlayed, Podium: PlayerPodium, Goalkeeping: PlayerGoalkeeping));
        else if (path == "/api/v1/players/by-id/" + PlayerId.ToString("D")) response = Json(Player);
        else if (path == "/api/v1/players/leo-reis/history") response = Paged(PlayerHistory ?? new[] { new PlayerHistoryResponse(Edition, Home, "Reis", DateTimeOffset.UtcNow, null) });
        else response = new HttpResponseMessage(HttpStatusCode.NotFound);
        return Task.FromResult(response);
    }
}
