using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Viw.Contracts.Admin;
using Viw.Contracts.Catalog;
using Viw.Mvc.Services;

namespace Viw.Mvc.Tests;

public sealed class PortalTests
{
    [Fact]
    public async Task Visit_captures_only_submitted_searches_on_search_pages()
    {
        await using var fixture = new PortalFixture();
        var visits = new VisitCapture();
        using var factory = fixture.WithWebHostBuilder(web => web.UseSetting("Visits:Key", Guid.NewGuid().ToString("N"))
            .ConfigureServices(services => services.AddHttpClient("visits").ConfigurePrimaryHttpMessageHandler(() => visits)));
        using var client = factory.CreateClient();
        foreach (var (url, expected) in new (string Url, string? Expected)[] {
            ("/wiki/jogadores?busca=%20L%C3%A9o%20&pesquisa=1", "Léo"),
            ("/wiki/jogadores?busca=L%C3%A9o", null),
            ("/wiki?busca=%20&pesquisa=1", null),
            ("/wiki/jogadores/leo-reis?busca=teste&pesquisa=1", null),
            ("/estatisticas?busca=Aurora&pesquisa=1", "Aurora")
        }) {
            var html = await client.GetStringAsync(url);
            if (expected != null) html.ShouldContain("name=\"pesquisa\" value=\"1\"");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var visit = await visits.Items.Reader.ReadAsync(timeout.Token);
            visit.Path.ShouldBe(url.Split('?')[0]);
            visit.SearchTerm.ShouldBe(expected);
        }
    }

    private sealed class VisitCapture : HttpMessageHandler
    {
        public System.Threading.Channels.Channel<PortalVisit> Items { get; } =
            System.Threading.Channels.Channel.CreateUnbounded<PortalVisit>();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == $"/internal/players/{FixtureApi.PlayerId:D}/ratings")
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new RatingSummary(0, 0, 0, 0, 0, 0, 0, null)) };
            request.RequestUri.AbsolutePath.ShouldBe("/internal/visits");
            var visit = await request.Content!.ReadFromJsonAsync<PortalVisit>(ct);
            await Items.Writer.WriteAsync(visit.ShouldNotBeNull(), ct);
            return new(HttpStatusCode.NoContent);
        }
    }

    [Theory]
    [InlineData(null, "TCP=2; HTTPS=0; TCP_ERROR=0")]
    [InlineData("GET", "TCP=0; HTTPS=2; TCP_ERROR=1")]
    [InlineData("SET", "TCP=1; HTTPS=1; TCP_ERROR=1")]
    public async Task Tcp_miss_uses_https_only_on_transport_failure(string? fail, string expected)
    {
        var rest = new TestUpstash();
        await using var fixture = new PortalFixture { Tcp = new TestTcp(fail), Upstash = rest };
        using var client = fixture.CreateClient();
        using var first = await client.GetAsync("/campeonatos");
        first.EnsureSuccessStatusCode();
        first.Headers.GetValues("X-Viw-Transport").Single().ShouldBe(expected);
        first.Headers.GetValues("X-Viw-Cache").Single().ShouldContain("MISS=1; ERROR=0");
        using var second = await client.GetAsync("/campeonatos");
        second.Headers.GetValues("X-Viw-Cache").Single().ShouldContain("L1=1");
        second.Headers.GetValues("X-Viw-Transport").Single().ShouldBe("TCP=0; HTTPS=0; TCP_ERROR=0");
        if (fail is not null)
        {
            await using var other = new PortalFixture { Upstash = rest };
            using var restClient = other.CreateClient();
            using var response = await restClient.GetAsync("/campeonatos");
            response.Headers.GetValues("X-Viw-Cache").Single().ShouldContain("L2=1");
        }
    }

    private sealed class TestTcp(string? fail) : IPortalStore
    {
        public Task<byte[]?> GetAsync(string key, CancellationToken ct) =>
            fail == "GET" ? throw new TimeoutException() : Task.FromResult<byte[]?>(null);

        public Task SetAsync(string key, byte[] data, TimeSpan ttl, CancellationToken ct) =>
            fail == "SET" ? throw new StackExchange.Redis.RedisServerException("NOPERM") : Task.CompletedTask;
    }

    [Fact]
    public async Task Rest_cache_writes_with_expiration_then_serves_the_next_request()
    {
        var store = new TestUpstash();
        await using var fixture = new PortalFixture { Upstash = store };
        using var client = fixture.CreateClient();
        using var first = await client.GetAsync("/campeonatos");
        first.EnsureSuccessStatusCode();
        first.Headers.GetValues("X-Viw-Cache").Single().ShouldBe("HIT=0; MISS=1; ERROR=0; BYPASS=0; L1=0; L2=0");
        fixture.Api.Requests.Clear();
        using var second = await client.GetAsync("/campeonatos");
        second.EnsureSuccessStatusCode();
        second.Headers.GetValues("X-Viw-Cache").Single().ShouldBe("HIT=1; MISS=0; ERROR=0; BYPASS=0; L1=1; L2=0");
        store.Reads.ShouldBe(1);
        fixture.Api.Requests.ShouldNotContain(url => url.StartsWith("/api/v1/championships"));

        await using var other = new PortalFixture { Upstash = store };
        using var otherClient = other.CreateClient();
        using var third = await otherClient.GetAsync("/campeonatos");
        third.EnsureSuccessStatusCode();
        third.Headers.GetValues("X-Viw-Cache").Single().ShouldContain("L1=0; L2=1");
        await otherClient.GetStringAsync("/campeonatos");
        store.Reads.ShouldBe(2);
        other.Api.Requests.ShouldNotContain(url => url.StartsWith("/api/v1/championships"));
    }

    [Fact]
    public async Task Concurrent_cold_requests_share_the_same_load()
    {
        var store = new TestUpstash();
        await using var fixture = new PortalFixture { Upstash = store };
        using var client = fixture.CreateClient();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => client.GetStringAsync("/campeonatos")));
        store.Reads.ShouldBe(1);
        fixture.Api.Requests.Count(url => url.StartsWith("/api/v1/championships")).ShouldBe(1);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("SET")]
    public async Task Rest_failure_preserves_page_and_suspends_cache(string operation)
    {
        await using var fixture = new PortalFixture { Upstash = new TestUpstash(operation) };
        using var client = fixture.CreateClient();
        using var first = await client.GetAsync("/campeonatos");
        first.EnsureSuccessStatusCode();
        first.Headers.GetValues("X-Viw-Cache").Single().ShouldContain("ERROR=1");
        using var second = await client.GetAsync("/campeonatos");
        second.EnsureSuccessStatusCode();
        second.Headers.GetValues("X-Viw-Cache").Single().ShouldContain("BYPASS=1");
    }

    private sealed class TestUpstash(string? fail = null) : HttpMessageHandler
    {
        public int Reads;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> values = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            request.RequestUri!.AbsoluteUri.ShouldBe("https://test.upstash.io/");
            request.Method.ShouldBe(HttpMethod.Post);
            request.Headers.Authorization!.ToString().ShouldBe("Bearer test-token");
            var command = (await request.Content!.ReadFromJsonAsync<string[]>(ct))!;
            if (command[0] == fail) return new(HttpStatusCode.Unauthorized);
            if (command[0] == "GET")
            {
                Interlocked.Increment(ref Reads);
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { result = values.GetValueOrDefault(command[1]) }) };
            }
            command[0].ShouldBe("SET");
            command[3].ShouldBe("EX");
            command[4].ShouldBe("3600");
            values[command[1]] = command[2];
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { result = "OK" }) };
        }
    }

    [Theory]
    [InlineData("/campeonatos")]
    [InlineData("/estatisticas")]
    [InlineData("/versus")]
    [InlineData("/wiki")]
    public async Task Public_pages_reuse_catalog_reads(string path)
    {
        await using var fixture = new PortalFixture { Upstash = new TestUpstash() };
        using var client = fixture.CreateClient();
        await client.GetStringAsync(path);
        fixture.Api.Requests.ShouldContain(url => url.StartsWith("/api/v1/championships") || url.StartsWith("/api/v1/players"));
        fixture.Api.Requests.Clear();
        await client.GetStringAsync(path);
        fixture.Api.Requests.Single().ShouldBe("/api/v1/raio-x/visibility");
    }

    [Fact]
    public async Task Wiki_retries_invalid_json_and_separates_searches()
    {
        await using var fixture = new PortalFixture { Upstash = new TestUpstash() };
        using var client = fixture.CreateClient();
        fixture.Api.Malformed = true;
        using var failed = await client.GetAsync("/wiki?busca=leo");
        failed.IsSuccessStatusCode.ShouldBeFalse();
        fixture.Api.Malformed = false;
        await client.GetStringAsync("/wiki?busca=leo");
        fixture.Api.Requests.Clear();
        await client.GetStringAsync("/wiki?busca=reis");
        fixture.Api.Requests.Single(url => url.StartsWith("/api/v1/players")).ShouldContain("search=reis");
    }

    [Fact]
    public async Task Wiki_shows_each_club_but_counts_edition_cards_once_in_the_chart()
    {
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "Liga", 2026, 1, "Archived", "UTC", null, null);
        var first = new TeamResponse(FixtureApi.HomeId, "Aurora", null);
        var second = new TeamResponse(FixtureApi.AwayId, "Estrela", null);
        var entry = new PlayerHistoryResponse(edition, first, "Reis", DateTimeOffset.UtcNow, null,
            Statistics: new(2, 1, 0, 3, 0, 0), Results: new(first, 3, 2, 1, 0, 6, 3), Discipline: new(4, 1));
        fixture.Api.PlayerHistory = [entry, entry, entry with {
            Team = second, Statistics = new(1, 0, 0, 2, 0, 0), Results = new(second, 2, 1, 0, 1, 3, 3)
        }];
        using var client = fixture.CreateClient();
        var html = await client.GetStringAsync("/wiki/jogadores/leo-reis");
        var clubs = Regex.Match(html, """<ul class="wiki-clubs">[\s\S]*?</ul>""").Value;
        Regex.Matches(clubs, "<li>").Count.ShouldBe(2);
        clubs.ShouldContain("3 (2)");
        clubs.ShouldContain("2 (1)");
        var bar = Regex.Matches(html, """<li data-played="[^>]+>""").ShouldHaveSingleItem().Value;
        foreach (var (metric, value) in new[] { ("played", 5), ("goals", 3), ("wins", 3), ("draws", 1), ("losses", 1), ("yellow", 4), ("red", 1) })
            bar.ShouldContain($"data-{metric}=\"{value}\"");
    }

    [Fact]
    public async Task Wiki_accepts_one_report_per_submission_and_preserves_invalid_input()
    {
        await using var fixture = new PortalFixture();
        fixture.Api.PlayerHistory = [];
        using var client = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var html = await client.GetStringAsync("/wiki/jogadores/leo-reis");
        var path = $"/wiki/jogadores/{FixtureApi.PlayerId:D}/relatar";
        html.ShouldContain($"action=\"{path}#relatar\"");
        Regex.Matches(html, """<dialog id="relatar"[^>]*>[\s\S]*?<form class="wiki-report"[\s\S]*?</form>\s*</div>\s*</dialog>""").Count.ShouldBe(1);
        var fields = new Dictionary<string, string> { ["Category"] = "Equipe ausente", ["MissingTeams"] = "Aurora" };
        (await client.PostAsync(path, new FormUrlEncodedContent(fields))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        fields["__RequestVerificationToken"] = Regex.Match(html, """name="__RequestVerificationToken"[^>]*value="([^"]+)""").Groups[1].Value;
        var invalid = await client.PostAsync(path, new FormUrlEncodedContent(fields));
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await invalid.Content.ReadAsStringAsync()).ShouldContain("value=\"Aurora\"");
        fields["Details"] = "Falta o Aurora em 2025.";
        var sent = await client.PostAsync(path, new FormUrlEncodedContent(fields));
        sent.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        sent.Headers.Location!.OriginalString.ShouldBe("/wiki/jogadores/leo-reis#relatar");
        fixture.Api.Requests.Count(x => x.StartsWith("/internal/wiki-reports/")).ShouldBe(1);
        (await client.GetStringAsync(sent.Headers.Location)).ShouldContain("Relato enviado.");
    }

    [Fact]
    public async Task Games_open_the_first_round_without_the_old_wiki_page()
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/campeonatos/{FixtureApi.Slug}/jogos"));
        html.ShouldContain("<h2>Rodada 1</h2>");
        html.ShouldNotContain("Memória da copa");
        fixture.Api.Requests.ShouldContain(x => x.Contains($"roundId={FixtureApi.RoundId:D}"));
        using var removed = await client.GetAsync($"/wiki/campeonatos/{FixtureApi.Slug}");
        removed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/estatisticas/invencibilidade")]
    public async Task Footer_navigation_matches_the_main_menu(string path)
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        string[] Links(string label)
        {
            var nav = Regex.Match(html, $"""<nav[^>]*aria-label="{label}"[^>]*>([\s\S]*?)</nav>""");
            nav.Success.ShouldBeTrue();
            return Regex.Matches(nav.Groups[1].Value, """<a\s+[^>]*href="([^"]+)"[^>]*>([^<]+)</a>""")
                .Select(x => $"{x.Groups[1].Value}|{x.Groups[2].Value}").ToArray();
        }
        var main = Links("Navegação principal");
        main.ShouldBe(new[] { "/|Início", "/campeonatos|Campeonatos", "/estatisticas|Estatísticas", "/raio-x|RAIO-X", "/versus|Versus", "/wiki|Wiki VIW" });
        Links("Navegação do rodapé").ShouldBe(main);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/estatisticas/jogadores")]
    [InlineData("/premiacoes")]
    [InlineData("/equipes/20000000-0000-0000-0000-000000000001")]
    [InlineData("/jogos/40000000-0000-0000-0000-000000000001")]
    public async Task Every_championship_player_name_and_photo_opens_one_shared_edition_dialog(string suffix)
    {
        await using var fixture = new PortalFixture();
        fixture.Api.Archived = true;
        fixture.Api.EditionPlayerStatistics = new(7, 1, 0, 3, 0, 0);
        fixture.Api.MatchPlayers = [new(FixtureApi.PlayerId, "Léo Reis", FixtureApi.HomeId, 1, 0, 0, 1, true, FixtureApi.PlayerId)];
        using var client = fixture.CreateClient();
        var html = await client.GetStringAsync("/campeonatos/" + FixtureApi.Slug + suffix);
        var buttons = Regex.Matches(html, """<button[^>]*data-player-details-url="[^"]+"[\s\S]*?</button>""");
        buttons.Count.ShouldBeGreaterThan(0);
        foreach (Match button in buttons)
        {
            button.Value.ShouldContain("aria-haspopup=\"dialog\"");
            button.Value.ShouldContain("/campeonatos/" + FixtureApi.Slug);
            button.Value.ShouldNotContain("/wiki");
        }
        buttons.Any(button => button.Value.Contains("/imagens/sourceplayers/", StringComparison.Ordinal)).ShouldBeTrue();
        html.ShouldNotContain("/wiki/jogadores/leo-reis");
        html.ShouldNotContain($"/wiki/jogadores/id/{FixtureApi.PlayerId:D}");
        Regex.Matches(html, "<dialog id=\"edition-player-dialog\"").Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("leo-reis")]
    public async Task General_edition_modal_shows_optional_wiki_link_only_inside_details(string? wikiSlug)
    {
        await using var fixture = new PortalFixture();
        fixture.Api.EditionPlayerWikiSlug = wikiSlug;
        fixture.Api.EditionPlayerWithoutTeam = true;
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync($"/campeonatos/{FixtureApi.Slug}/jogadores/{FixtureApi.PlayerId:D}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.ShouldContain("Números na competição");
        html.ShouldContain("Equipe não informada nesta edição.");
        html.ShouldNotContain("<html");
        if (wikiSlug is null) html.ShouldNotContain("/wiki");
        else html.ShouldContain("href=\"/wiki/jogadores/leo-reis\"");
        response.Headers.GetValues("X-Robots-Tag").ShouldContain("noindex");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        fixture.Api.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("2026-11-04T15:40:00Z", "04 nov 2026 · 12:40")]
    [InlineData("2026-11-04T01:15:00Z", "03 nov 2026 · 22:15")]
    [InlineData("2026-11-04T10:00:00+05:00", "04 nov 2026 · 02:00")]
    public void Dates_always_use_brasilia_without_a_visible_offset(string instant, string expected)
    {
        PortalFormat.Date(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture))
            .ShouldMatch("^" + expected.Replace("nov ", @"nov\.? ") + "$");
        PortalFormat.Date(null).ShouldBe("Data a confirmar");
    }

    [Theory]
    [InlineData("jogos/40000000-0000-0000-0000-000000000001")]
    [InlineData("jogos")]
    public async Task Match_times_have_no_visible_offset(string suffix)
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/campeonatos/{FixtureApi.Slug}/{suffix}"));
        html.ShouldMatch(@"01 nov\.? 2026 · 14:00");
        html.ShouldNotContain("(-03:00)");
    }

    [Fact]
    public async Task Match_sheet_separates_teams_and_shows_edition_photos_with_or_without_wiki_identity()
    {
        await using var fixture = new PortalFixture();
        var linkedSource = Guid.NewGuid();
        var unlinkedSource = Guid.NewGuid();
        var awaySource = Guid.NewGuid();
        fixture.Api.MatchPlayers =
        [
            new(FixtureApi.PlayerId, "Jogador Aurora", FixtureApi.HomeId, 0, 1, 0, 1, true, linkedSource),
            new(null, "Sem identidade Wiki", FixtureApi.HomeId, null, null, null, null, false, unlinkedSource),
            new(null, "Jogador Estrela", FixtureApi.AwayId, 2, 0, 1, 1, true, awaySource)
        ];
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/campeonatos/{FixtureApi.Slug}/jogos/{FixtureApi.MatchId:D}"));
        var teams = Regex.Matches(html, """<article class="match-sheet-team"[\s\S]*?</article>""");
        teams.Count.ShouldBe(2);
        teams[0].Value.ShouldContain("Aurora");
        teams[0].Value.ShouldContain("Jogador Aurora");
        teams[0].Value.ShouldContain("Sem identidade Wiki");
        teams[0].Value.ShouldNotContain("Jogador Estrela");
        teams[1].Value.ShouldContain("Estrela");
        teams[1].Value.ShouldContain("Jogador Estrela");
        teams[1].Value.ShouldNotContain("Jogador Aurora");
        foreach (var source in new[] { linkedSource, unlinkedSource, awaySource })
            html.ShouldContain($"/imagens/sourceplayers/{source:D}?editionId={FixtureApi.EditionId:D}");
        teams[0].Value.ShouldContain(">—</td>");
        teams[0].Value.ShouldContain(">0</td>");
        teams[1].Value.ShouldContain(">2</td>");
        html.ShouldNotContain("<th>Equipe</th>");
        foreach (Match table in Regex.Matches(html, @"<table\b[\s\S]*?</table>"))
        {
            Regex.Matches(table.Value, @"<th(?:\s[^>]*)?>").Count.ShouldBe(5);
            table.Value.ShouldNotContain(">Súmula</th>");
            table.Value.ShouldNotContain(">Completa</span>");
            table.Value.ShouldNotContain(">Parcial</span>");
            var body = Regex.Match(table.Value, @"<tbody>[\s\S]*?</tbody>").Value;
            foreach (Match row in Regex.Matches(body, @"<tr>[\s\S]*?</tr>"))
                Regex.Matches(row.Value, @"<td(?:\s[^>]*)?>").Count.ShouldBe(5);
        }
    }

    [Fact]
    public async Task Match_sheet_preserves_unassigned_players_without_attributing_them_to_a_team()
    {
        await using var fixture = new PortalFixture();
        fixture.Api.MatchPlayers =
        [
            new(null, "Jogador sem equipe reconhecida", Guid.NewGuid(), 1, 0, 0, 1, false)
        ];
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/campeonatos/{FixtureApi.Slug}/jogos/{FixtureApi.MatchId:D}"));
        var teams = Regex.Matches(html, """<article class="match-sheet-team"[\s\S]*?</article>""");
        teams.Count.ShouldBe(3);
        teams[0].Value.ShouldContain("Nenhum jogador registrado");
        teams[1].Value.ShouldContain("Nenhum jogador registrado");
        teams[0].Value.ShouldNotContain("Jogador sem equipe reconhecida");
        teams[1].Value.ShouldNotContain("Jogador sem equipe reconhecida");
        teams[2].Value.ShouldContain("Equipe não identificada");
        teams[2].Value.ShouldContain("Jogador sem equipe reconhecida");
        teams[2].Value.ShouldContain("<img");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Match_sheet_handles_empty_team_and_unavailable_sheet(bool empty)
    {
        await using var fixture = new PortalFixture();
        if (empty) fixture.Api.MatchPlayers = [];
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/campeonatos/{FixtureApi.Slug}/jogos/{FixtureApi.MatchId:D}"));
        if (empty)
        {
            html.ShouldContain("A súmula ainda não está disponível.");
            html.ShouldNotContain("class=\"match-sheet-grid\"");
        }
        else
        {
            html.ShouldContain("Nenhum jogador registrado na súmula desta equipe.");
            html.ShouldContain($"/imagens/players/{FixtureApi.PlayerId:D}?editionId={FixtureApi.EditionId:D}");
            Regex.Matches(html, @"<table\b").Count.ShouldBe(1);
        }
    }

    [Theory]
    [InlineData("players")]
    [InlineData("teams")]
    [InlineData("roster")]
    [InlineData("match")]
    [InlineData("history")]
    public async Task Sortable_tables_include_all_api_pages_without_a_second_server_pager(string grid)
    {
        await using var fixture = new PortalFixture();
        var players = Enumerable.Range(1, 45).Select(i =>
            new PlayerResponse(Guid.NewGuid(), "grid-" + i, "Grid " + i, null)).ToArray();
        var teams = players.Select(p => new TeamResponse(p.Id, p.Name, null)).ToArray();
        fixture.Api.PlayerStatisticsRows = players.Select(p => new PlayerStatisticsResponse(p, new(10, 2, 1, 3, 0, 0))).ToArray();
        fixture.Api.TeamStatisticsRows = teams.Select(t => new TeamStatisticsResponse(t, 3, 1, 1, 1, 10, 2)).ToArray();
        fixture.Api.RosterPlayers = players.Select(p => new RosterPlayerResponse(p, p.Name, "10", "Atacante", DateTimeOffset.UtcNow, null)).ToArray();
        fixture.Api.MatchPlayers = players.Select(p => new MatchPlayerResponse(p.Id, p.Name, FixtureApi.HomeId, 10, 2, 1, 1, true)).ToArray();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "Copa de Teste", 2026, 2, "Active", "UTC", null, null);
        fixture.Api.PlayerHistory = teams.Select(t => new PlayerHistoryResponse(edition, t, t.Name, DateTimeOffset.UtcNow, null)).ToArray();
        var root = "/campeonatos/" + FixtureApi.Slug;
        var path = grid switch
        {
            "players" => root + "/estatisticas/jogadores",
            "teams" => root + "/estatisticas/equipes",
            "roster" => root + "/equipes/" + FixtureApi.HomeId.ToString("D"),
            "match" => root + "/jogos/" + FixtureApi.MatchId.ToString("D"),
            _ => "/wiki/jogadores/leo-reis"
        };
        using var client = fixture.CreateClient();
        var html = await client.GetStringAsync(path + "?page=2");
        var body = Regex.Match(html, @"<tbody>[\s\S]*?</tbody>").Value;
        Regex.Matches(body, "<tr>").Count.ShouldBe(45);
        body.ShouldContain("Grid 45");
        html.ShouldContain("data-table-page=\"2\"");
        html.ShouldMatch(@"/lib/datatables/dataTables\.min(?:\.[a-z0-9]+)?\.js");
        html.ShouldMatch(@"/lib/datatables/dataTables\.bootstrap5\.min(?:\.[a-z0-9]+)?\.css");
        html.ShouldMatch(@"/lib/datatables/viw-theme(?:\.[a-z0-9]+)?\.css");
        html.ShouldContain("<script>document.documentElement.classList.add(\"js\");</script>");
        html.ShouldNotContain("class=\"pagination-wrap\"");
        fixture.Api.Requests.Any(request => request.Contains("page=3", StringComparison.Ordinal)).ShouldBeTrue();
        using var missing = await client.GetAsync(path + "?page=4");
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(7, 2, 2)]
    public async Task Player_statistics_show_only_game_total_without_records_column(int games, int unknown, int incomplete)
    {
        await using var fixture = new PortalFixture();
        fixture.Api.EditionPlayerStatistics = new(11, 1, 0, games, unknown, incomplete);
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/campeonatos/{FixtureApi.Slug}/estatisticas/jogadores"));
        var table = Regex.Match(html, @"<table\b[\s\S]*?</table>").Value;
        Regex.Matches(table, @"<th(?:\s[^>]*)?>").Count.ShouldBe(5);
        var cells = Regex.Matches(table, @"<td(?:\s[^>]*)?>([\s\S]*?)</td>");
        cells.Count.ShouldBe(5);
        Regex.Replace(cells[4].Groups[1].Value, "<[^>]*>", "").Trim().ShouldBe(games.ToString());
        table.ShouldNotContain("Registros");
        table.ShouldNotContain("confirmados");
        table.ShouldNotContain("sem confirmação");
        table.ShouldNotContain("parciais");
        table.ShouldNotContain("pendências");
    }

    [Fact]
    public async Task Selection_orders_positions_and_lists_unmarked_players_last()
    {
        await using var fixture = new PortalFixture();
        string?[] positions = [null, "Atacante", "Ala", "Meia", "Zagueiro", "Goleiro", "Meio-campo", "Goleiro"];
        fixture.Api.EditionAwards = positions.Select((position, i) => new AwardResponse(Guid.NewGuid(),
            "selection-championship", "Seleção do campeonato", "Championship", null, null, Guid.NewGuid(),
            $"Jogador {i}", null, null, position, DateTimeOffset.UtcNow)).ToArray();
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/campeonatos/{FixtureApi.Slug}/premiacoes"));
        Regex.Matches(html, "<span class=\"status\">([^<]+)</span>").Select(m => m.Groups[1].Value)
            .ShouldBe(new[] { "Goleiro", "Goleiro", "Zagueiro", "Meia", "Meio-campo", "Ala", "Atacante", "Jogador de linha" });
    }

    [Fact]
    public async Task Selection_shows_one_poster_and_both_players()
    {
        await using var fixture = new PortalFixture();
        var photo = Guid.NewGuid();
        var award = new AwardResponse(Guid.NewGuid(), "selection-championship", "Seleção do campeonato", "Championship",
            null, null, FixtureApi.PlayerId, "Primeiro goleiro", null, null, "Goleiro", DateTimeOffset.UtcNow) { SelectionPhotoId = photo };
        var match = award with { Code = "official-match-mvp", MatchId = Guid.NewGuid(), SelectionPhotoId = null, Position = null };
        fixture.Api.EditionAwards = [award, .. Enumerable.Range(1, 25).Select(i => match with { Id = Guid.NewGuid(), PlayerName = $"Craque {i}" }),
            award with { Id = Guid.NewGuid(), SourcePlayerId = Guid.NewGuid(), PlayerName = "Segundo goleiro" }];
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/campeonatos/{FixtureApi.Slug}/premiacoes"));
        Regex.Matches(html, $"<img src=\"/imagens/selections/{photo}\"").Count.ShouldBe(1);
        Regex.Matches(html, "<h3>Seleção do campeonato</h3>").Count.ShouldBe(1);
        Regex.Matches(html, "<h3>Craque da partida</h3>").Count.ShouldBe(1);
        html.IndexOf("Segundo goleiro", StringComparison.Ordinal).ShouldBeLessThan(html.IndexOf("<h3>Craque da partida", StringComparison.Ordinal));
        html.ShouldContain("Craque 25");
        html.ShouldContain("Primeiro goleiro");
        html.ShouldContain("Segundo goleiro");
    }

    [Fact]
    public async Task Automatic_shared_top_scorer_recognitions_are_visible_in_modal_awards_and_wiki()
    {
        await using var fixture=new PortalFixture();
        fixture.Api.Archived=true;
        var edition=new EditionResponse(FixtureApi.EditionId,Guid.Empty,FixtureApi.Slug,"Copa de Teste",2026,2,"Archived","UTC",null,null);
        var award=new AwardResponse(Guid.NewGuid(),"official-top-scorer","Artilheiro do campeonato","Championship",
            null,null,FixtureApi.PlayerId,"Léo Reis",null,null,null,null,Automatic:true);
        fixture.Api.EditionPlayerAwards=[award];
        fixture.Api.EditionAwards=[award,award with {Id=Guid.NewGuid(),SourcePlayerId=Guid.NewGuid(),PlayerName="Outro artilheiro"}];
        fixture.Api.PlayerAwards=[new(edition,award,null,null)];
        using var client=fixture.CreateClient();
        var modal=WebUtility.HtmlDecode(await client.GetStringAsync($"/campeonatos/{FixtureApi.Slug}/equipes/{FixtureApi.HomeId:D}/jogadores/{FixtureApi.PlayerId:D}"));
        modal.ShouldContain("Artilheiro do campeonato");
        modal.ShouldContain("Reconhecimento automático pela liderança de gols");
        var awards=WebUtility.HtmlDecode(await client.GetStringAsync($"/campeonatos/{FixtureApi.Slug}/premiacoes"));
        Regex.Matches(awards,"<article class=\"award-card\">").Count.ShouldBe(2);
        awards.ShouldContain("Outro artilheiro");
        awards.ShouldContain("todos os líderes empatados");
        var wiki=WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        wiki.ShouldContain("Artilharia automática da edição encerrada");
        wiki.ShouldNotContain("Estatísticas não concedem prêmios automaticamente");
    }

    [Fact]
    public async Task Roster_opens_edition_modal_instead_of_linking_to_wiki()
    {
        await using var fixture=new PortalFixture();
        using var client=fixture.CreateClient();
        var html=await client.GetStringAsync($"/campeonatos/{FixtureApi.Slug}/equipes/{FixtureApi.HomeId:D}");
        var table=Regex.Match(html,@"<table\b[\s\S]*?</table>").Value;
        table.ShouldNotContain("/wiki");
        table.ShouldContain($"data-player-details-url=\"/campeonatos/{FixtureApi.Slug}/equipes/{FixtureApi.HomeId:D}/jogadores/{FixtureApi.PlayerId:D}\"");
        table.ShouldContain("aria-haspopup=\"dialog\"");
        html.ShouldContain("<dialog id=\"edition-player-dialog\"");
        fixture.Api.Requests.ShouldNotContain(x=>x.StartsWith("/api/v1/players"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Edition_player_partial_contains_only_edition_details_and_final_position_when_archived(bool archived)
    {
        await using var fixture=new PortalFixture();
        fixture.Api.Archived=archived;
        using var client=fixture.CreateClient();
        using var response=await client.GetAsync($"/campeonatos/{FixtureApi.Slug}/equipes/{FixtureApi.HomeId:D}/jogadores/{FixtureApi.PlayerId:D}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html=WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.ShouldContain("Léo Reis");
        html.ShouldContain("Números na competição");
        html.ShouldContain("2º lugar");
        html.ShouldContain("Dados parciais");
        html.ShouldNotContain("/wiki");
        html.ShouldNotContain("<html");
        html.ShouldNotContain(">Registro<");
        html.ShouldNotContain("Registro:");
        html.ShouldNotContain("Aberto");
        if(archived) {html.ShouldContain("Posição final de Aurora");html.ShouldContain("1º lugar");}
        else html.ShouldNotContain("Posição final");
        response.Headers.GetValues("X-Robots-Tag").ShouldContain("noindex");
        fixture.Api.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Edition_player_errors_are_explicit(bool missing)
    {
        await using var fixture=new PortalFixture();
        fixture.Api.MissingEditionPlayer=missing;
        fixture.Api.Fail=!missing;
        using var client=fixture.CreateClient();
        using var response=await client.GetAsync($"/campeonatos/{FixtureApi.Slug}/equipes/{FixtureApi.HomeId:D}/jogadores/{FixtureApi.PlayerId:D}");
        response.StatusCode.ShouldBe(missing?HttpStatusCode.NotFound:HttpStatusCode.ServiceUnavailable);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Roster_shows_goals_and_cards_without_registration_status(bool closed)
    {
        await using var fixture = new PortalFixture();
        fixture.Api.RosterObservedUntil = closed ? DateTimeOffset.UtcNow : null;
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/campeonatos/{FixtureApi.Slug}/equipes/{FixtureApi.HomeId:D}"));
        var table = Regex.Match(html, @"<table\b[\s\S]*?</table>").Value;
        table.ShouldNotContain("Registro");
        table.ShouldNotContain("Aberto");
        table.ShouldNotContain("Encerrado");
        table.ShouldContain("Gols");
        table.ShouldContain(">CA</abbr>");
        table.ShouldContain(">CV</abbr>");
        var values = Regex.Matches(table, @"class=""numeric[^""]*"">([^<]+)</td>")
            .Select(x=>x.Groups[1].Value).ToArray();
        values.ShouldBe(new[]{"4","5","2"});
        html.ShouldContain("edição inteira");
    }

    [Fact]
    public async Task Roster_keeps_missing_statistics_distinct_from_zero()
    {
        await using var fixture = new PortalFixture();
        fixture.Api.RosterStatistics = null;
        fixture.Api.RosterDiscipline = null;
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/campeonatos/{FixtureApi.Slug}/equipes/{FixtureApi.HomeId:D}"));
        var values = Regex.Matches(html, @"class=""numeric[^""]*"">([^<]+)</td>")
            .Select(x=>x.Groups[1].Value).ToArray();
        values.ShouldBe(new[]{"—","—","—"});
    }

    [Fact]
    public async Task Group_tables_render_team_rows_not_only_headings()
    {
        await using var fixture = new PortalFixture();
        var home = new StandingRow(new(FixtureApi.HomeId,"Aurora",null),1,3,1,1,0,0,2,0);
        var away = new StandingRow(new(FixtureApi.AwayId,"Estrela",null),1,1,1,0,1,0,0,0);
        fixture.Api.Overview = new([
            new(new(FixtureApi.PhaseId,"Primeira fase",1),[],[home,away],[
                new(new(Guid.NewGuid(),FixtureApi.PhaseId,"Grupo A",1),[home]),
                new(new(Guid.NewGuid(),FixtureApi.PhaseId,"Grupo B",2),[away])])],[]);
        using var client = fixture.CreateClient();
        var html = await client.GetStringAsync("/campeonatos/"+FixtureApi.Slug+"/primeira-fase");
        var tables = Regex.Matches(html, @"<table\b[\s\S]*?</table>");
        tables.Count.ShouldBeGreaterThanOrEqualTo(2);
        foreach (var (index, team) in new[] { (0,"Aurora"), (1,"Estrela") })
        {
            var body = Regex.Match(tables[index].Value, @"<tbody>[\s\S]*?</tbody>").Value;
            Regex.Matches(body, "<tr>").Count.ShouldBe(1);
            body.ShouldContain(team);
        }
    }

    [Fact]
    public async Task Every_wiki_profile_shows_all_record_labels_but_hides_individual_awards_without_grants()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        // Assert
        foreach (var label in new[] { "Partidas em que mais fez gols", "Maior vitória", "Maior derrota",
            "Melhor classificação", "Pior classificação", "Maior sequência de vitórias", "Maior sequência de derrotas" })
            html.ShouldContain(label);
        html.ShouldContain("Sem registro disponível.");
        html.ShouldNotContain("Prêmios individuais");
        html.ShouldNotContain("premios-individuais");
    }

    [Fact]
    public async Task Career_and_gallery_keep_team_crests_and_frames_for_editions_without_photos()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug,
            "Copa de Teste", 2026, 1, "Archived", "America/Sao_Paulo", null, null);
        fixture.Api.PlayerHistory = [
            new(edition, new(FixtureApi.HomeId, "Aurora", null), "Reis", DateTimeOffset.UtcNow, null),
            new(edition with { Id = Guid.NewGuid(), Year = 2025 }, new(FixtureApi.AwayId, "Estrela", null),
                "Reis", DateTimeOffset.UtcNow, null, ImageUrl: "https://example.invalid/photo.png")
        ];
        using var client = fixture.CreateClient();
        // Act
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        var career = Regex.Match(html, """<section id="carreira">[\s\S]*?</section>""").Value;
        var gallery = Regex.Match(html, """<section id="galeria">[\s\S]*?</section>""").Value;
        // Assert
        foreach (var team in new[] { FixtureApi.HomeId, FixtureApi.AwayId })
        {
            career.ShouldContain($"/imagens/teams/{team}");
            gallery.ShouldContain($"/imagens/teams/{team}");
        }
        Regex.Matches(gallery, "<figure>").Count.ShouldBe(2);
        gallery.ShouldContain($"src=\"{PortalFormat.PlaceholderPortrait}\"");
        gallery.ShouldContain("Foto não disponível.");
        gallery.ShouldContain($"data-media-placeholder=\"{PortalFormat.PlaceholderPortrait}\"");
        gallery.ShouldContain("text=Sem+foto");
        html.ShouldNotContain("player-placeholder.svg");
        gallery.ShouldNotContain("https://example.invalid/photo.png");
    }

    [Fact]
    public async Task Wiki_renders_global_records_and_confirmed_award_context_not_just_history_statistics()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug,
            "Copa antiga", 2024, 1, "Archived", "America/Sao_Paulo", null, null);
        var home = new TeamResponse(FixtureApi.HomeId, "Aurora", null);
        var away = new TeamResponse(FixtureApi.AwayId, "Estrela", null);
        var game = new PlayerMatchRecordResponse(edition,
            new(FixtureApi.MatchId, edition.Id, null, null, home, away,
                new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero), null, null, "Finished", 7, 0, 1),
            home.Id, 5, true);
        fixture.Api.PlayerRecords = new([game], [game], [], [new(edition, home, 1)], [], [new([game])], [], false);
        fixture.Api.PlayerAwards = [new(edition,
            new(Guid.NewGuid(), "selection-round", "Seleção da rodada", "Round", null, FixtureApi.RoundId,
                FixtureApi.PlayerId, "Léo Reis", null, null, "Atacante", DateTimeOffset.UtcNow), "Rodada 3", null)];
        using var client = fixture.CreateClient();
        // Act
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        // Assert
        html.ShouldContain("Aurora 7 × 0 Estrela");
        html.ShouldContain("5 gols do jogador");
        html.ShouldContain("1º lugar");
        html.ShouldContain("Copa antiga");
        html.ShouldContain("Rodada 3");
        html.ShouldContain("Atacante");
        html.ShouldContain("rodada=" + FixtureApi.RoundId);
        html.ShouldContain("href=\"#premios-individuais\"");
        html.ShouldContain("<h3>Seleção da rodada</h3>");
        html.ShouldNotContain("wiki-award-trophy");
        html.ShouldNotContain("<h3>Artilheiro do campeonato</h3>");
        html.ShouldNotContain("Nenhum prêmio confirmado nesta categoria.");
        html.ShouldNotContain("Mais gols entre as participações desta");
    }

    [Fact]
    public async Task Wiki_highlights_best_player_goalkeeper_and_top_scorer_awards()
    {
        await using var fixture = new PortalFixture();
        var bestPlayerEdition = new EditionResponse(Guid.NewGuid(), Guid.Empty, "liga-2024",
            "La Liga", 2024, 1, "Archived", "America/Sao_Paulo", null, null);
        var bestGoalkeeperEdition = new EditionResponse(Guid.NewGuid(), Guid.Empty, "copa-2025",
            "Copa de 2025", 2025, 2, "Archived", "America/Sao_Paulo", null, null);
        AwardResponse Award(string code, string name) => new(Guid.NewGuid(), code, name, "Championship",
            null, null, FixtureApi.PlayerId, "Léo Reis", null, null, null, DateTimeOffset.UtcNow);
        fixture.Api.PlayerAwards =
        [
            new(bestGoalkeeperEdition, Award("official-best-goalkeeper", "Melhor goleiro do campeonato"), null, null),
            new(bestPlayerEdition, Award("official-ballon-dor", "Ballon d’Or do campeonato"), null, null),
            new(bestPlayerEdition, Award("official-top-scorer", "Artilheiro do campeonato"), null, null),
            new(bestGoalkeeperEdition, Award("top-scorer", "Artilheiro do campeonato"), null, null)
        ];
        using var client = fixture.CreateClient();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        var awards = Regex.Match(html, """<div class="wiki-awards">[\s\S]*?</div>""").Value;
        var featured = Regex.Matches(awards, """<article class="wiki-award-featured">[\s\S]*?</article>""");

        featured.Count.ShouldBe(4);
        featured[0].Value.ShouldContain("src=\"/images/bola-de-ouro.");
        featured[0].Value.ShouldContain("alt=\"Bola de Ouro\"");
        featured[0].Value.ShouldContain("Melhor jogador do campeonato (Ballon d’Or)");
        featured[0].Value.ShouldContain("La Liga · 2024/1");
        featured[1].Value.ShouldContain("Melhor goleiro do campeonato");
        featured[1].Value.ShouldContain("src=\"/images/luva-de-ouro.");
        featured[1].Value.ShouldContain("alt=\"Luva de Ouro\"");
        featured[1].Value.ShouldContain("Copa de 2025 · 2025/2");
        featured[2].Value.ShouldContain("Artilheiro do campeonato");
        featured[2].Value.ShouldContain("src=\"/images/chuteira-de-ouro.");
        featured[2].Value.ShouldContain("alt=\"Chuteira de Ouro\"");
        featured[2].Value.ShouldContain("La Liga · 2024/1");
        featured[2].Value.ShouldNotContain("Copa de 2025");
        featured[3].Value.ShouldContain("alt=\"Chuteira de Ouro\"");
        featured[3].Value.ShouldContain("Copa de 2025 · 2025/2");
        featured[3].Value.ShouldNotContain("La Liga");
        Regex.Matches(awards, "Prêmio conquistado").Count.ShouldBe(4);
    }

    [Fact]
    public async Task Wiki_connections_keep_all_ties_accessible_after_the_first_three()
    {
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug,
            "Copa de Teste", 2026, 2, "Active", "UTC", null, null);
        var opponents = Enumerable.Range(1, 10).Select(i =>
            new PlayerConnectionResponse(new(Guid.NewGuid(), $"jogador-{i:D2}", $"Jogador {i:D2}", null), 5, null)).ToArray();
        var unlinkedId = Guid.NewGuid();
        var teammate = new PlayerConnectionResponse(new(unlinkedId, "", "Sem vínculo", null), 1, edition);
        fixture.Api.PlayerConnections = new(opponents, [opponents[0]], [], [teammate]);
        using var client = fixture.CreateClient();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        var section = Regex.Match(html, """<section id="confrontos-companheiros">[\s\S]*?</section>""").Value;
        var cards = Regex.Matches(section, """<article>[\s\S]*?</article>""").Select(x => x.Value).ToArray();
        cards.Length.ShouldBe(4);
        cards[0].ShouldContain("Jogadores que mais enfrentou");
        cards[1].ShouldContain("Jogadores que mais venceu");
        cards[2].ShouldContain("Jogadores para quem mais perdeu");
        cards[3].ShouldContain("Jogadores com quem mais jogou");
        html.ShouldContain("href=\"#confrontos-companheiros\"");
        var details = Regex.Match(cards[0], """<details class="wiki-connection-more">[\s\S]*?</details>""").Value;
        details.ShouldContain("Ver mais");
        details.ShouldContain("(7)");
        details.ShouldContain("Ver menos");
        var visible = cards[0][..cards[0].IndexOf("<details", StringComparison.Ordinal)];
        for (var i = 1; i <= 3; i++)
        {
            visible.ShouldContain($"Jogador {i:D2}");
            details.ShouldNotContain($"Jogador {i:D2}");
        }
        for (var i = 4; i <= 10; i++)
        {
            visible.ShouldNotContain($"Jogador {i:D2}");
            details.ShouldContain($"Jogador {i:D2}");
        }
        cards[0].ShouldContain("href=\"/wiki/jogadores/jogador-01\"");
        cards[0].ShouldContain("5 vezes");
        cards[1].ShouldNotContain("<details");
        cards[2].ShouldContain("Nenhum jogador registrado nesta lista.");
        cards[3].ShouldContain("Sem vínculo");
        cards[3].ShouldContain("Copa de Teste · 2026/2");
        cards[3].ShouldContain($"/imagens/sourceplayers/{unlinkedId:D}?editionId={FixtureApi.EditionId:D}");
        cards[3].ShouldContain("1 vez");
        cards[3].ShouldNotContain("/wiki/jogadores/");
        fixture.Api.Requests.ShouldContain("/api/v1/players/leo-reis/connections");
    }

    [Fact]
    public async Task Wiki_does_not_replace_missing_connections_with_empty_success()
    {
        await using var fixture = new PortalFixture();
        fixture.Api.PlayerConnections = null;
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync("/wiki/jogadores/leo-reis");
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Wiki_infobox_uses_global_cups_games_cards_and_results_independently_of_history_page()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        fixture.Api.CupsPlayed = 6;
        fixture.Api.PlayerStats = new(7, 12, 2, 51, 1, 0);
        fixture.Api.PlayerResults = new(51, 30, 10, 11);
        using var client = fixture.CreateClient();
        // Act
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        var infobox = Regex.Match(html, """<aside class="wiki-infobox[^"]*"[\s\S]*?</aside>""").Value;
        // Assert
        foreach (var (label, value) in new[] { ("Copas disputadas", 6), ("Jogos", 51), ("Gols", 7),
            ("Cartões amarelos", 12), ("Cartões vermelhos", 2), ("Vitórias", 30), ("Empates", 10), ("Derrotas", 11) })
            Regex.IsMatch(infobox, $@"<dt>{label}</dt>\s*<dd>{value}</dd>").ShouldBeTrue(label);
        html.ShouldNotContain("Presenças");
        html.ShouldNotContain("presenças");
        html.ShouldNotContain("Participações registradas");
    }

    [Theory]
    [InlineData(1, "Atual campeão")]
    [InlineData(2, "Atual vice-campeão")]
    [InlineData(3, "3º lugar na última edição")]
    [InlineData(4, null)]
    public async Task Wiki_celebrates_only_the_latest_archived_podium(int position, string? title)
    {
        await using var fixture = new PortalFixture();
        fixture.Api.Archived = true;
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, "copa", "Copa de Teste", 2026, 2, "Archived", "America/Sao_Paulo", null, null);
        PlayerHistoryResponse Entry(EditionResponse cup, int place, string team) =>
            new(cup, new(Guid.NewGuid(), team, null), "Reis", DateTimeOffset.UtcNow, null, FinalPosition: place);
        var previous = Entry(edition with { Id = FixtureApi.PreviousEditionId, Year = 2025 }, 1, "Anterior");
        fixture.Api.PlayerHistory = [previous, Entry(edition, 4, "Outra"), Entry(edition, position, "Aurora")];
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        if (title is null) html.ShouldNotContain("wiki-current-podium");
        else
        {
            html.ShouldContain($"class=\"wiki-current-podium\" data-place=\"{position}\"");
            html.ShouldContain($"<strong>{title}</strong>");
            html.ShouldContain("Copa de Teste 2026/2");
        }
        fixture.Api.PlayerHistory = [previous];
        (await client.GetStringAsync("/wiki/jogadores/leo-reis")).ShouldNotContain("wiki-current-podium");
    }

    [Theory]
    [InlineData(2, 3, 4, "gold")]
    [InlineData(0, 3, 4, "silver")]
    [InlineData(0, 0, 4, "bronze")]
    [InlineData(0, 0, 0, "")]
    public async Task Wiki_infobox_shows_global_podium_totals_and_uses_the_highest_achievement_theme(int titles, int runnersUp, int thirds, string theme)
    {
        // Arrange
        await using var fixture = new PortalFixture();
        fixture.Api.PlayerPodium = new(titles, runnersUp, thirds);
        using var client = fixture.CreateClient();
        // Act
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        var infobox = Regex.Match(html, """<aside class="wiki-infobox[^"]*"[\s\S]*?</aside>""").Value;
        // Assert
        foreach (var (label, value) in new[] { ("Títulos", titles), ("Vice-campeonatos", runnersUp), ("Terceiros lugares", thirds) })
            Regex.IsMatch(infobox, $@"<dt>{label}</dt>\s*<dd>{value}</dd>").ShouldBeTrue(label);
        if (theme.Length > 0) infobox.ShouldContain("wiki-infobox-" + theme);
        else infobox.ShouldNotContain("wiki-infobox-");
        html.ShouldNotContain("href=\"#conquistas\"");
        html.ShouldNotContain("id=\"conquistas\"");
        html.ShouldNotContain("Títulos e pódios");
        html.ShouldContain("<div class=\"table-responsive\">");
        html.ShouldNotContain("rolagem horizontal");
        html.ShouldContain("<th><abbr title=\"Gols por jogo\">G/J</abbr></th>");
    }

    [Fact]
    public async Task Wiki_biography_tells_the_career_from_the_recorded_data()
    {
        await using var fixture = new PortalFixture();
        EditionResponse Edition(int id, string name, int year, int semester, string status) =>
            new(Guid.Parse($"10000000-0000-0000-0000-00000000010{id}"), Guid.Empty, "copa-" + id, name, year, semester, status, "America/Sao_Paulo", null, null);
        var northeast = Edition(1, "Copa do Nordeste", 2023, 1, "Archived");
        var league = Edition(2, "La Liga", 2024, 2, "Archived");
        var italian = Edition(3, "Campeonato Italiano", 2026, 1, "Active");
        PlayerHistoryResponse Passage(EditionResponse edition, string team, long goals, long games, int? position) =>
            new(edition, new(Guid.NewGuid(), team, null), "Reis", DateTimeOffset.UtcNow, null,
                Statistics: new(goals, 0, 0, games, 0, 0), FinalPosition: position);
        fixture.Api.PlayerHistory = [Passage(italian, "Lazio", 0, 2, null), Passage(league, "Aurora", 3, 7, 1), Passage(northeast, "Sport", 16, 9, 2)];
        fixture.Api.PlayerStats = new(19, 5, 0, 18, 0, 0);
        fixture.Api.PlayerResults = new(18, 10, 1, 7);
        fixture.Api.PlayerPodium = new(1, 1, 0);
        AwardResponse Award(string code) => new(Guid.NewGuid(), code, code, "Championship", null, null, FixtureApi.PlayerId, "Léo Reis", null, null, null, DateTimeOffset.UtcNow);
        fixture.Api.PlayerAwards = [new(northeast, Award("top-scorer"), null, null), new(league, Award("top-scorer"), null, null), new(league, Award("ballon-dor"), null, null)];
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        var paragraphs = Regex.Matches(Regex.Match(html, """<div class="wiki-biography">[\s\S]*?</div>""").Value, @"<p>([\s\S]*?)</p>")
            .Select(x => Regex.Replace(Regex.Replace(x.Groups[1].Value, "<[^>]+>", ""), @"\s+", " ").Trim()).ToArray();
        paragraphs.ShouldBe([
            "Léo Reis é um jogador da comunidade VIW. Estreou na Copa do Nordeste (2023), defendendo Sport, e soma 3 copas disputadas por 3 equipes: Sport, Aurora e Lazio. Atualmente disputa o Campeonato Italiano (2026) por Lazio.",
            "Ao todo, o arquivo registra 18 jogos e 19 gols em partidas encerradas, média de 1,06 gol por jogo. Nos jogos com placar conhecido, foram 10 vitórias, 1 empate e 7 derrotas. Na disciplina, recebeu 5 cartões amarelos e nenhum vermelho.",
            "Sua temporada mais artilheira foi na Copa do Nordeste (2023), com 16 gols em 9 jogos por Sport. Foi campeão com Aurora em La Liga (2024). No total, soma 1 título e 1 vice-campeonato. Entre os reconhecimentos individuais do arquivo estão: Artilheiro do campeonato (2 vezes) e Craque do campeonato (Ballon d’Or).",
            "Na Copa do Nordeste (2023), defendeu Sport: 9 jogos e 16 gols, com o vice-campeonato. Em La Liga (2024), jogou por Aurora: 7 jogos e 3 gols, com o título. No Campeonato Italiano (2026), representou Lazio: 2 jogos e nenhum gol (campeonato em andamento)."
        ]);
        html.ShouldContain("<strong>Léo Reis</strong> é um jogador");
    }

    [Fact]
    public async Task Wiki_distinguishes_goalkeeper_editions_and_describes_only_their_recorded_performance()
    {
        await using var fixture = new PortalFixture();
        var goalkeeperCup = new EditionResponse(FixtureApi.PreviousEditionId, Guid.Empty, FixtureApi.PreviousSlug,
            "Campeonato Italiano", 2025, 2, "Archived", "UTC", null, null);
        var fieldCup = goalkeeperCup with { Id = FixtureApi.EditionId, Slug = FixtureApi.Slug, Name = "Copa do Mundo", Year = 2026, Semester = 1 };
        var otherFieldCup = fieldCup with { Id = Guid.NewGuid(), Slug = "outra-copa", Name = "Outra Copa", Semester = 2 };
        fixture.Api.PlayerHistory =
        [
            new(otherFieldCup, new(Guid.NewGuid(), "Portugal", null), "Reis", DateTimeOffset.UtcNow, null),
            new(fieldCup, new(FixtureApi.HomeId, "Brasil", null), "Reis", DateTimeOffset.UtcNow, null, Position: "Atacante"),
            new(goalkeeperCup, new(FixtureApi.AwayId, "Lecce", null), "Reis", DateTimeOffset.UtcNow, null, Position: "Goleiro")
        ];
        fixture.Api.PlayerGoalkeeping = new([goalkeeperCup], 7, 6, 2, 12, 1);
        using var client = fixture.CreateClient();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        var career = Regex.Match(html, """<section id="carreira">[\s\S]*?</section>""").Value;
        var passages = Regex.Matches(career, """<article>[\s\S]*?</article>""").Select(x => x.Value).ToArray();
        var goaliePassage = passages.Single(x => x.Contains("Lecce", StringComparison.Ordinal));
        var fieldPassage = passages.Single(x => x.Contains("Brasil", StringComparison.Ordinal));
        var otherFieldPassage = passages.Single(x => x.Contains("Portugal", StringComparison.Ordinal));
        goaliePassage.ShouldContain("Campeonato Italiano");
        goaliePassage.ShouldContain("Posição nesta copa:</strong> Goleiro");
        fieldPassage.ShouldContain("Copa do Mundo");
        fieldPassage.ShouldContain("Posição nesta copa:</strong> Atacante (jogador de linha)");
        otherFieldPassage.ShouldContain("Posição nesta copa:</strong> Jogador de linha");
        html.ShouldContain("No arquivo, está identificado como goleiro no Campeonato Italiano (2025).");
        html.ShouldContain("6 jogos com participação confirmada e placar conhecido");
        html.ShouldContain("suas equipes sofreram 12 gols");
        html.ShouldContain("2 jogos sem sofrer gols (33,3%)");
        html.ShouldContain("Nessas edições, marcou 1 gol em partidas encerradas.");
        html.ShouldContain("o arquivo não informa minutos nem trocas de goleiro");
    }

    [Fact]
    public void Goalkeeper_biography_does_not_invent_performance_without_recorded_games()
    {
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug,
            "Copa de Teste", 2026, 1, "Active", "UTC", null, null);
        var player = new PlayerDetailResponse(new(FixtureApi.PlayerId, "ana", "Ana", null), new(0, 0, 0, 0, 0, 0),
            Goalkeeping: new([edition], 0, 0, 0, 0, 0));
        var biography = PlayerBiography.Paragraphs(player, []);
        biography.ShouldContain(x => x.Contains("identificado como goleiro na Copa de Teste (2026)", StringComparison.Ordinal) &&
            x.Contains("Ainda não há jogos com participação confirmada e placar conhecido", StringComparison.Ordinal));
        biography.ShouldNotContain(x => x.Contains("sofreram", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, "não houve jogo sem sofrer gols")]
    [InlineData(1, "houve 1 jogo sem sofrer gols")]
    public void Goalkeeper_biography_uses_the_correct_singular_wording(int cleanSheets, string expected)
    {
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug,
            "Copa de Teste", 2026, 1, "Active", "UTC", null, null);
        var player = new PlayerDetailResponse(new(FixtureApi.PlayerId, "ana", "Ana", null), new(0, 0, 0, 0, 0, 0),
            Goalkeeping: new([edition], 1, 1, cleanSheets, 0, 0));
        PlayerBiography.Paragraphs(player, []).ShouldContain(x => x.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Wiki_biography_stays_factual_for_a_single_cup_without_goals_or_placement()
    {
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "EuroViw", 2024, 2, "Archived", "America/Sao_Paulo", null, null);
        var player = new PlayerDetailResponse(new(FixtureApi.PlayerId, "ana", "Ana", null), new(0, 0, 0, 1, 0, 0));
        Viw.Mvc.Services.PlayerBiography.Paragraphs(player, [new(edition, new(FixtureApi.HomeId, "Aurora ", null), "Ana", DateTimeOffset.UtcNow, null)])
            .ShouldBe([
                "Ana é um jogador da comunidade VIW. Sua participação registrada é em EuroViw (2024), defendendo Aurora.",
                "Ao todo, o arquivo registra 1 jogo e nenhum gol em partidas encerradas. Não há cartões registrados."
            ]);
        Viw.Mvc.Services.PlayerBiography.Paragraphs(player with { Statistics = new(0, 0, 0, 0, 0, 0) }, []).ShouldBe([
            "Ana é um jogador da comunidade VIW. As participações em copas ainda não estão disponíveis no arquivo.",
            "O arquivo ainda não registra jogos nem gols do jogador em partidas encerradas. Não há cartões registrados."
        ]);
    }

    [Theory]
    [InlineData("Archived", 3, "3º lugar")]
    [InlineData("Archived", null, "não disponível")]
    [InlineData("Active", null, "campeonato não encerrado")]
    [InlineData("Draft", null, "campeonato não encerrado")]
    [InlineData("Active", 3, "campeonato não encerrado")]
    public async Task Gallery_shows_only_known_final_positions_from_completed_editions(string status, int? position, string expected)
    {
        // Arrange
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug,
            "Copa de Teste", 2026, 1, status, "America/Sao_Paulo", null, null);
        fixture.Api.PlayerHistory = [new(edition, new(FixtureApi.HomeId, "Aurora", null),
            "Reis", DateTimeOffset.UtcNow, null, FinalPosition: position)];
        using var client = fixture.CreateClient();
        // Act
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        var gallery = Regex.Match(html, """<section id="galeria">[\s\S]*?</section>""").Value;
        // Assert
        gallery.ShouldContain("Classificação final: " + expected);
        Regex.Matches(gallery, "<figure>").Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("/campeonatos/copa-de-teste-2026/estatisticas/jogadores")]
    [InlineData("/campeonatos/copa-de-teste-2026/jogos/40000000-0000-0000-0000-000000000001")]
    public async Task Player_statistics_and_match_sheets_use_games_labels(string path)
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        var html = await client.GetStringAsync(path);
        // Assert
        html.ShouldContain("""<abbr title="Jogos">J</abbr>""");
        html.ShouldNotContain("Presença");
        html.ShouldNotContain("presença");
    }

    [Theory]
    [InlineData("/wiki/jogadores", "/api/v1/players")]
    [InlineData("/campeonatos", "/api/v1/championships")]
    [InlineData("/campeonatos/copa-de-teste-2026/equipes", "/api/v1/championships/copa-de-teste-2026/teams")]
    [InlineData("/campeonatos/copa-de-teste-2026/jogos", "/api/v1/championships/copa-de-teste-2026/matches")]
    public async Task Card_listings_request_complete_rows_for_two_and_three_columns(string path, string apiPath)
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        using var response = await client.GetAsync(path);
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var request = fixture.Api.Requests.Select(x => new Uri("http://api.test" + x))
            .Single(x => x.AbsolutePath == apiPath);
        QueryHelpers.ParseQuery(request.Query)["pageSize"].ToString().ShouldBe("24");
    }

    [Fact]
    public async Task Player_pages_render_twenty_four_distinct_cards_without_losing_records()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        fixture.Api.PlayerList = Enumerable.Range(1, 48)
            .Select(i => new PlayerResponse(Guid.NewGuid(), $"jogador-{i}", $"Jogador {i}", null)).ToArray();
        using var client = fixture.CreateClient();
        // Act
        var first = await client.GetStringAsync("/wiki/jogadores");
        var second = await client.GetStringAsync("/wiki/jogadores?page=2");
        using var beyondLast = await client.GetAsync("/wiki/jogadores?page=3");
        // Assert
        Regex.Matches(first, "class=\"player-tile\"").Count.ShouldBe(24);
        Regex.Matches(second, "class=\"player-tile\"").Count.ShouldBe(24);
        foreach (var player in fixture.Api.PlayerList.Take(24))
        {
            first.ShouldContain($"href=\"/wiki/jogadores/{player.Slug}\"");
            second.ShouldNotContain($"href=\"/wiki/jogadores/{player.Slug}\"");
        }
        foreach (var player in fixture.Api.PlayerList.Skip(24))
        {
            second.ShouldContain($"href=\"/wiki/jogadores/{player.Slug}\"");
            first.ShouldNotContain($"href=\"/wiki/jogadores/{player.Slug}\"");
        }
        beyondLast.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Wiki_displays_championship_cards_and_career_totals_in_the_table()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        fixture.Api.PlayerStats = new(5, 7, 3, 10, 0, 0);
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug,
            "Copa de Teste", 2026, 1, "Archived", "America/Sao_Paulo", null, null);
        var otherEdition = edition with { Id = Guid.NewGuid(), Name = "Outra Copa", Year = 2025 };
        fixture.Api.PlayerHistory = [
            new(edition, new(FixtureApi.HomeId, "Aurora", null), "Reis", DateTimeOffset.UtcNow, null,
                Statistics: new(3, 0, 0, 6, 0, 0), Discipline: new(5, 2)),
            new(otherEdition, new(FixtureApi.AwayId, "Estrela", null), "Reis", DateTimeOffset.UtcNow, null,
                Statistics: new(2, 0, 0, 4, 0, 0), Discipline: new(2, 1))
        ];
        using var client = fixture.CreateClient();
        // Act
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki/jogadores/leo-reis"));
        html = Regex.Replace(html, @">\s+<", "><");
        // Assert
        html.ShouldContain("title=\"Cartões amarelos no campeonato\">CA</abbr>");
        html.ShouldContain("title=\"Cartões vermelhos no campeonato\">CV</abbr>");
        html.ShouldContain("<td>5</td><td>2</td></tr>");
        html.ShouldContain("<td>2</td><td>1</td></tr>");
        html.ShouldContain("<td>7</td><td>3</td></tr></tfoot>");
        html.ShouldContain("7 cartões amarelos e 3 cartões vermelhos registrados.");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/campeonatos")]
    [InlineData("/campeonatos/copa-de-teste-2026")]
    [InlineData("/campeonatos/copa-de-teste-2026/equipes")]
    [InlineData("/campeonatos/copa-de-teste-2026/jogos")]
    [InlineData("/campeonatos/copa-de-teste-2026/estatisticas/jogadores")]
    [InlineData("/campeonatos/copa-de-teste-2026/estatisticas/equipes")]
    [InlineData("/campeonatos/copa-de-teste-2026/premiacoes")]
    [InlineData("/wiki")]
    [InlineData("/wiki/jogadores")]
    [InlineData("/wiki/jogadores/leo-reis")]
    public async Task Public_pages_render_on_server_with_metadata(string path)
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        using var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldContain("rel=\"canonical\"");
        html.ShouldContain("https://viw.test/");
        html.ShouldContain("og:title");
        WebUtility.HtmlDecode(html).ShouldContain("application/ld+json");
    }

    [Theory]
    [InlineData("/campeonatos/inexistente")]
    [InlineData("/wiki/jogadores/inexistente")]
    [InlineData("/rota-inexistente")]
    public async Task Missing_resources_return_real_not_found(string path)
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        using var response = await client.GetAsync(path);
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).ShouldContain("noindex");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Upstream_failure_returns_unavailable_instead_of_empty_success(bool malformed)
    {
        // Arrange
        await using var fixture = new PortalFixture();
        fixture.Api.Fail = !malformed;
        fixture.Api.Malformed = malformed;
        using var client = fixture.CreateClient();
        // Act
        using var response = await client.GetAsync("/campeonatos");
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync()).ShouldContain("noindex");
        response.Headers.RetryAfter.ShouldNotBeNull();
    }

    [Fact]
    public async Task Permanent_identifier_redirects_to_actual_canonical_slug()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient(new() { AllowAutoRedirect = false });
        // Act
        using var response = await client.GetAsync($"/wiki/jogadores/id/{FixtureApi.PlayerId}");
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.MovedPermanently);
        response.Headers.Location!.OriginalString.ShouldBe("/wiki/jogadores/leo-reis");
    }

    [Fact]
    public async Task Invalid_page_is_rejected_before_calling_api()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        using var response = await client.GetAsync("/campeonatos?page=0");
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        fixture.Api.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sitemap_uses_configured_origin_and_contains_player_and_match_links()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        var players = await client.GetStringAsync("/sitemaps/jogadores.xml");
        var matches = await client.GetStringAsync("/sitemaps/partidas.xml");
        // Assert
        players.ShouldContain("https://viw.test/wiki/jogadores/leo-reis");
        matches.ShouldContain(FixtureApi.MatchId.ToString());
    }

    [Fact]
    public async Task Development_can_disable_search_indexing()
    {
        // Arrange
        await using var fixture = new PortalFixture { Indexing = false };
        using var client = fixture.CreateClient();
        // Act
        var robots = await client.GetStringAsync("/robots.txt");
        using var sitemap = await client.GetAsync("/sitemap.xml");
        // Assert
        robots.ShouldContain("Disallow: /");
        sitemap.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
    [Theory]
    [InlineData("equipes/20000000-0000-0000-0000-000000000001")]
    [InlineData("jogos/40000000-0000-0000-0000-000000000001")]
    [InlineData("jogos/40000000-0000-0000-0000-000000000002")]
    public async Task Detail_pages_render_real_team_and_match_data(string suffix)
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        using var response = await client.GetAsync($"/campeonatos/{FixtureApi.Slug}/{suffix}");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldContain("Aurora");
    }

    [Fact]
    public async Task Untrusted_player_name_is_escaped_in_html_and_structured_data()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        fixture.Api.PlayerName = "</script><script>alert(1)</script>";
        using var client = fixture.CreateClient();
        // Act
        var html = await client.GetStringAsync("/wiki/jogadores/leo-reis");
        // Assert
        html.ShouldNotContain(fixture.Api.PlayerName);
        html.ShouldContain("&lt;/script&gt;");
        html.ShouldContain("\\u003C");
    }

    [Fact]
    public async Task Institutional_home_uses_original_content_before_first_publication()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        using var response = await client.GetAsync("/");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldContain("Sai do sofá.");
        html.ShouldContain("Agendar aula experimental");
        html.ShouldContain("href=\"https://wa.me/message/VEKIJIMYIVQEA1\"");
        html.ShouldContain("https://www.instagram.com/viwfuncionalsoccer/");
        html.ShouldContain("href=\"/campeonatos\"");
        fixture.Api.Requests.Single().ShouldBe("/api/v1/home");
    }
    [Fact]
    public async Task Finished_cup_displays_final_results_and_pending_best_player_without_redundant_sections()
    {
        // Arrange
        await using var fixture=new PortalFixture();fixture.Api.Archived=true;fixture.Api.MissingAward=true;
        using var client=fixture.CreateClient();
        // Act
        var html=WebUtility.HtmlDecode(await client.GetStringAsync("/campeonatos/"+FixtureApi.Slug));
        // Assert
        html.ShouldContain("Classificação final");
        html.ShouldContain("Resultado do campeonato");
        html.ShouldContain("Melhor jogador da copa");
        html.ShouldContain("Prêmio ainda não confirmado.");
        html.ShouldContain("Melhores ataques");
        html.ShouldContain("Piores defesas");
        html.ShouldNotContain("Jogos por fase");
        html.ShouldNotContain("Quem entra em campo.");
        html.ShouldNotContain("scorers-preview");
        html.ShouldContain("/primeira-fase");
    }
    [Fact]
    public async Task Confirmed_ballon_dor_and_missing_best_goalkeeper_are_shown_separately()
    {
        // Arrange
        await using var fixture=new PortalFixture();fixture.Api.Archived=true;
        using var client=fixture.CreateClient();
        // Act
        var html=WebUtility.HtmlDecode(await client.GetStringAsync("/campeonatos/"+FixtureApi.Slug));
        // Assert
        html.ShouldContain("Léo Reis");
        html.ShouldContain("<h3>Melhor jogador da copa</h3>");
        html.ShouldContain("<h3>Melhor goleiro do campeonato</h3>");
        html.ShouldContain("<p class=\"muted\">Prêmio ainda não confirmado.</p>");
    }
    [Fact]
    public async Task Wiki_profile_has_career_statistics_gallery_and_methodology()
    {
        // Arrange
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        // Act
        var html = await client.GetStringAsync("/wiki/jogadores/leo-reis");
        // Assert
        html.ShouldContain("id=\"carreira\"");
        html.ShouldContain("id=\"estatisticas\"");
        html.ShouldContain("id=\"galeria\"");
        html.ShouldContain("id=\"metodologia\"");
        html.ShouldContain("Totais da carreira");
    }
}
