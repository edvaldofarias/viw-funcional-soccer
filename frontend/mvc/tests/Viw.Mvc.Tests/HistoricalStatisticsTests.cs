using System.Net;
using System.Text.RegularExpressions;
using Viw.Contracts.Catalog;

namespace Viw.Mvc.Tests;

public sealed class HistoricalStatisticsTests
{
    [Theory]
    [InlineData("/estatisticas/goleadas", "Partidas", "")]
    [InlineData("/estatisticas/dream-team", "Jogadores", PlayerCategories)]
    [InlineData("/estatisticas/copas-artilheiros", "Copas", "copas-gols,copas-cartoes,copas-artilheiros")]
    [InlineData("/estatisticas/copas-cartoes", "Copas", "copas-gols,copas-cartoes,copas-artilheiros")]
    [InlineData("/estatisticas/trios", "Jogadores", PlayerCategories)]
    [InlineData("/estatisticas/gols-por-jogo", "Jogadores", PlayerCategories)]
    [InlineData("/estatisticas/goleiros-menos-vazados", "Jogadores", PlayerCategories)]
    [InlineData("/estatisticas/mais-campeoes", "Jogadores", PlayerCategories)]
    [InlineData("/estatisticas/vitorias-primeira-fase", "Jogadores", PlayerCategories)]
    [InlineData("/estatisticas/vitorias-segunda-fase", "Jogadores", PlayerCategories)]
    [InlineData("/estatisticas", "Times", "campanhas,ataques,defesas,sem-sofrer,invencibilidade,sem-vitoria,cartoes-equipes")]
    [InlineData("/estatisticas/sem-vitoria", "Times", "campanhas,ataques,defesas,sem-sofrer,invencibilidade,sem-vitoria,cartoes-equipes")]
    public async Task Historical_navigation_switches_groups_and_lists_only_the_active_group_categories(
        string path, string group, string categories)
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        string Href(string id) => id == "campanhas" ? "/estatisticas" : "/estatisticas/" + id;
        var groups = Regex.Match(html, """<nav class="segment-nav historical-switch" aria-label="Grupos de estatística">[\s\S]*?</nav>""").Value;
        Regex.Matches(groups, "<a [^>]*>([^<]*)</a>").Select(x => x.Groups[1].Value).ShouldBe(["Partidas", "Copas", "Jogadores", "Times"]);
        foreach (var target in new[] { "goleadas", "copas-gols", "vitorias", "campanhas" })
            groups.ShouldContain($"href=\"{Href(target)}\"");
        Regex.Matches(groups, "aria-current").Count.ShouldBe(1);
        Regex.IsMatch(groups, $"""<a class="active" aria-current="true" href="[^"]*">{group}</a>""").ShouldBeTrue();
        if (categories.Length == 0) {
            html.ShouldNotContain("historical-menu");
            return;
        }
        var nav = Regex.Match(html, """<nav class="historical-nav" aria-label="Tipos de estatística">[\s\S]*?</nav>""").Value;
        Regex.Matches(nav, "href=\"([^\"]*)\"").Select(x => x.Groups[1].Value).ShouldBe(categories.Split(',').Select(Href));
        var active = path.StartsWith("/estatisticas/vitorias-", StringComparison.Ordinal) ? "/estatisticas/vitorias" : path;
        nav.ShouldContain($"aria-current=\"page\" href=\"{active}\"");
        html.IndexOf("historical-switch", StringComparison.Ordinal).ShouldBeLessThan(html.IndexOf("historical-nav", StringComparison.Ordinal));
        html.ShouldNotContain("header-search");
    }

    private const string PlayerCategories = "vitorias,derrotas,aproveitamento,invencibilidade-jogadores,sem-vitoria-jogadores,artilheiros,gols,gols-por-jogo,hat-tricks,duplas,trios,goleiros-menos-vazados,goleiros-artilheiros,mais-campeoes,cartoes-jogadores,dream-team";

    [Theory]
    [InlineData("primeira-fase", "vitorias-primeira-fase")]
    [InlineData("mata-mata", "vitorias-segunda-fase")]
    public async Task Wins_filter_preserves_search_and_edition_and_links_to_compatible_rankings(string phase, string category)
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var edition = FixtureApi.PreviousEditionId;
        var response = await client.GetAsync($"/estatisticas/vitorias?fase={phase}&edicao={edition:D}&busca=Ana");
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var location = response.Headers.Location!;
        location.OriginalString.ShouldStartWith($"/estatisticas/{category}?");
        var html = await client.GetStringAsync(location);
        html.ShouldContain($"value=\"{phase}\" selected=\"selected\"");
        html.ShouldContain("value=\"Ana\"");
        html.ShouldContain($"href=\"/estatisticas/derrotas?edicao={edition:D}\"");
        html.ShouldContain($"href=\"/estatisticas?edicao={edition:D}\"");
        html.ShouldContain("href=\"/estatisticas/dream-team\"");
        html.ShouldContain("action=\"/estatisticas/vitorias\"");
    }

    [Fact]
    public async Task Dream_team_displays_tabs_scores_vacancies_and_rules_below_cards()
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/dream-team"));
        Regex.Matches(html, "role=\"tabpanel\"").Count.ShouldBe(3);
        foreach (var medal in new[] { "Ouro", "Prata", "Bronze" }) html.ShouldContain($">{medal}</button>");
        html.ShouldContain("37 pts");
        html.ShouldContain("1 vaga aberta");
        html.ShouldContain("10 vagas abertas");
        html.ShouldContain("Vitória no mata-mata: +6");
        html.IndexOf("Critérios de pontuação", StringComparison.Ordinal).ShouldBeGreaterThan(html.IndexOf("37 pts", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Medal_table_prioritizes_titles_then_silver_then_bronze_and_shares_tied_positions()
    {
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "Copa", 2026, 2, "Archived", "UTC", null, null);
        PlayerPodiumRankingResponse Row(string name, int gold, int silver, int bronze) =>
            new(new(Guid.NewGuid(), name, name, null), new(gold, silver, bronze), [edition]);
        fixture.Api.PlayerPodiumRows = [Row("ana",0,4,1), Row("bia",1,1,3), Row("caio",1,2,0),
            Row("dani",1,2,1), Row("eva",2,0,0), Row("fred",1,2,1)];
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/mais-campeoes"));
        var rows = Regex.Matches(html, """<td data-order="(\d+)">\d+º</td>\s*<td [^>]*>\s*<a class="person-link" href="/wiki/jogadores/([^"]+)">""");
        rows.Select(x => x.Groups[1].Value + ":" + x.Groups[2].Value)
            .ShouldBe(["1:eva","2:dani","2:fred","4:caio","5:bia","6:ana"]);
        var filtered = await client.GetStringAsync("/estatisticas/mais-campeoes?busca=ana");
        filtered.ShouldContain("/wiki/jogadores/ana");
        filtered.ShouldNotContain("/wiki/jogadores/eva");
    }

    [Fact]
    public async Task General_rankings_list_big_blowouts_and_only_later_phases_as_knockout()
    {
        await using var fixture = new PortalFixture();
        var home = new TeamResponse(FixtureApi.HomeId, "Aurora", null);
        var away = new TeamResponse(FixtureApi.AwayId, "Estrela", null);
        MatchResponse Match(Guid id, int homeScore, int awayScore, string status = "Finished") =>
            new(id, FixtureApi.EditionId, FixtureApi.PhaseId, FixtureApi.RoundId, home, away,
                DateTimeOffset.UtcNow, null, null, status, homeScore, awayScore, 1);
        var groupGame = Match(Guid.NewGuid(), 9, 4);
        var quarterPhaseId = Guid.NewGuid();
        var quarterFinal = Match(FixtureApi.MatchId, 8, 1) with { PhaseId = quarterPhaseId };
        var closeGame = Match(Guid.NewGuid(), 4, 0) with { PhaseId = quarterPhaseId };
        var belowThreshold = Match(Guid.NewGuid(), 3, 0);
        var futureGame = Match(Guid.NewGuid(), 10, 0, "Scheduled");
        fixture.Api.MatchRows = [groupGame, quarterFinal, closeGame, belowThreshold, futureGame];
        fixture.Api.Overview = new(
        [
            new(new(FixtureApi.PhaseId, "Primeira fase", 1), [groupGame, belowThreshold], [], []),
            new(new(quarterPhaseId, "Quartas de final", 2), [quarterFinal, closeGame, futureGame], [], [])
        ], []);
        using var client = fixture.CreateClient();

        var allBlowouts = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleadas"));
        allBlowouts.ShouldContain("Aurora 8 x 1 Estrela");
        allBlowouts.ShouldContain("Aurora 9 x 4 Estrela");
        allBlowouts.ShouldContain("Aurora 4 x 0 Estrela");
        allBlowouts.ShouldNotContain("Aurora 3 x 0 Estrela");
        allBlowouts.ShouldNotContain("Aurora 10 x 0 Estrela");
        allBlowouts.IndexOf("Aurora 8 x 1 Estrela", StringComparison.Ordinal)
            .ShouldBeLessThan(allBlowouts.IndexOf("Aurora 9 x 4 Estrela", StringComparison.Ordinal));

        var firstPhase = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleadas?fase=primeira-fase"));
        firstPhase.ShouldContain("Aurora 9 x 4 Estrela");
        firstPhase.ShouldNotContain("Aurora 8 x 1 Estrela");
        firstPhase.ShouldNotContain("Aurora 4 x 0 Estrela");
        var knockoutBlowouts = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleadas?fase=mata-mata"));
        knockoutBlowouts.ShouldContain("Aurora 8 x 1 Estrela");
        knockoutBlowouts.ShouldContain("Aurora 4 x 0 Estrela");
        knockoutBlowouts.ShouldNotContain("Aurora 9 x 4 Estrela");
        knockoutBlowouts.ShouldContain("Quartas de final");
        knockoutBlowouts.ShouldContain("value=\"mata-mata\" selected=\"selected\"");
        knockoutBlowouts.ShouldContain("Limpar filtros");
    }

    [Fact]
    public async Task Match_rankings_include_all_editions_and_unphased_games_only_in_general()
    {
        await using var fixture = new PortalFixture();
        var home = new TeamResponse(FixtureApi.HomeId, "Aurora", null);
        var away = new TeamResponse(FixtureApi.AwayId, "Estrela", null);
        var current = new MatchResponse(FixtureApi.MatchId, FixtureApi.EditionId, FixtureApi.PhaseId, null,
            home, away, null, null, null, "Finished", 5, 0, 1);
        var old = new MatchResponse(Guid.NewGuid(), FixtureApi.PreviousEditionId, null, null,
            home, away, null, null, null, "Finished", null, null, 1);
        var unphasedBlowout = old with { Id = Guid.NewGuid(), HomeScore = 7, AwayScore = 1 };
        fixture.Api.MatchRows = [current];
        fixture.Api.PreviousEditionMatchRows = [old, unphasedBlowout];
        using var client = fixture.CreateClient();

        var blowouts = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleadas"));
        blowouts.ShouldContain("Aurora 7 x 1 Estrela");
        blowouts.ShouldContain("Copa Anterior · 2025");
        var knockout = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleadas?fase=mata-mata"));
        knockout.ShouldNotContain("Aurora 7 x 1 Estrela");
        var first = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleadas?fase=primeira-fase"));
        first.ShouldNotContain("Aurora 7 x 1 Estrela");
    }

    [Fact]
    public async Task Old_knockout_url_redirects_to_phase_filter_and_preserves_filters()
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var response = await client.GetAsync($"/estatisticas/goleadas-mata-mata?edicao={FixtureApi.PreviousEditionId:D}&busca=teste");
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldContain("/estatisticas/goleadas");
        response.Headers.Location.OriginalString.ShouldContain("fase=mata-mata");
        response.Headers.Location.OriginalString.ShouldContain($"edicao={FixtureApi.PreviousEditionId:D}");
        response.Headers.Location.OriginalString.ShouldContain("busca=teste");
        (await client.GetAsync("/estatisticas/goleadas?fase=invalida")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Goals_per_match_lists_each_qualifying_performance_across_editions()
    {
        await using var fixture = new PortalFixture();
        var home = new TeamResponse(FixtureApi.HomeId, "Aurora", null);
        var away = new TeamResponse(FixtureApi.AwayId, "Estrela", null);
        MatchResponse Match(Guid id, Guid edition, string status = "Finished") =>
            new(id, edition, null, null, home, away, null, null, null, status, 5, 1, 1);
        var first = Match(FixtureApi.MatchId, FixtureApi.EditionId);
        var second = Match(Guid.NewGuid(), FixtureApi.EditionId);
        var old = Match(Guid.NewGuid(), FixtureApi.PreviousEditionId);
        var future = Match(FixtureApi.FutureId, FixtureApi.EditionId, "Scheduled");
        var player = new PlayerResponse(FixtureApi.PlayerId, "ana", "Ana Oficial", null);
        fixture.Api.PlayerList = [player];
        fixture.Api.MatchRows = [first, first, second, future];
        fixture.Api.PreviousEditionMatchRows = [old];
        fixture.Api.MatchPlayersByMatch = new()
        {
            [first.Id] = [new(player.Id, "Ana Original", home.Id, 4, 0, 0, null, false, Guid.NewGuid()),
                new(null, "Dois gols", away.Id, 2, 0, 0, 1, true, Guid.NewGuid())],
            [second.Id] = [new(player.Id, "Ana Original", home.Id, 3, 0, 0, 1, true, Guid.NewGuid())],
            [old.Id] = [new(null, "Bia", away.Id, 5, 0, 0, 1, true, Guid.NewGuid())],
            [future.Id] = [new(null, "Futuro", home.Id, 9, 0, 0, 1, true, Guid.NewGuid())]
        };
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/gols-por-jogo"));
        var rows = Regex.Matches(Regex.Match(html, @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>")
            .Select(x => x.Value).ToArray();
        rows.Length.ShouldBe(3);
        rows[0].ShouldContain("Bia");
        rows[0].ShouldContain("5 gols");
        rows[1].ShouldContain("Ana Oficial");
        rows[1].ShouldContain("4 gols");
        rows[1].ShouldContain("Súmula incompleta");
        rows[1].ShouldContain($"/campeonatos/{FixtureApi.Slug}/jogos/{first.Id:D}");
        rows[2].ShouldContain("3 gols");
        html.ShouldNotContain("Dois gols");
        html.ShouldNotContain("Futuro");
        var filtered = WebUtility.HtmlDecode(await client.GetStringAsync($"/estatisticas/gols-por-jogo?edicao={FixtureApi.PreviousEditionId:D}"));
        var filteredRows = Regex.Match(filtered, @"<tbody>[\s\S]*?</tbody>").Value;
        filteredRows.ShouldContain("Bia");
        filteredRows.ShouldNotContain("Ana Oficial");
        var searched = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/gols-por-jogo?busca=Ana%20Original"));
        Regex.Matches(Regex.Match(searched, @"<tbody>[\s\S]*?</tbody>").Value, "<tr>").Count.ShouldBe(2);
    }

    [Fact]
    public async Task Old_match_cards_url_redirects_to_cup_cards_preserving_filters()
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var response = await client.GetAsync($"/estatisticas/jogos-cartoes?edicao={FixtureApi.PreviousEditionId:D}&busca=teste");
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldContain("/estatisticas/copas-cartoes");
        response.Headers.Location.OriginalString.ShouldContain($"edicao={FixtureApi.PreviousEditionId:D}");
        response.Headers.Location.OriginalString.ShouldContain("busca=teste");
    }

    [Theory]
    [InlineData("/estatisticas", false)]
    [InlineData("/estatisticas/ataques", false)]
    [InlineData("/estatisticas/cartoes-jogadores", false)]
    [InlineData("/estatisticas/invencibilidade", false)]
    [InlineData("/estatisticas/copas-gols", true)]
    [InlineData("/estatisticas/copas-cartoes", true)]
    [InlineData("/estatisticas/copas-artilheiros", true)]
    public async Task Historical_grids_show_the_edition_logo_once_per_row(string path, bool cupRanking)
    {
        await using var fixture = new PortalFixture();
        fixture.Api.EditionPlayerStatistics = new(2, 1, 0, 1, 0, 0);
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        var rows = Regex.Matches(html, @"<tbody>[\s\S]*?</tbody>")
            .SelectMany(body => Regex.Matches(body.Value, @"<tr>[\s\S]*?</tr>").Select(row => row.Value)).ToArray();
        rows.Length.ShouldBeGreaterThan(0);
        foreach (var row in rows)
        {
            var cells = Regex.Matches(row, @"<td(?:\s[^>]*)?>[\s\S]*?</td>").Select(cell => cell.Value).ToArray();
            var logo = $"/imagens/editions/{FixtureApi.EditionId:D}";
            cells[cupRanking ? 1 : 2].ShouldContain(logo);
            Regex.Matches(row, Regex.Escape(logo)).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Wiki_opens_player_directory_and_keeps_filters_on_the_same_route()
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/wiki?busca=Leo"));
        html.ShouldContain("href=\"/wiki/jogadores/leo-reis\"");
        html.ShouldContain("action=\"/wiki\"");
        html.ShouldNotContain("Uma memória para cada copa");
        html.ShouldContain("href=\"/estatisticas\"");
    }

    [Theory]
    [InlineData("VEV", 0)]
    [InlineData("VEEDEV", 4)]
    [InlineData("DVEE", 1)]
    [InlineData("EED", 3)]
    public async Task Winless_streak_requires_a_loss_and_includes_preceding_draws(string results, int expected)
    {
        await using var fixture = new PortalFixture();
        var home = new TeamResponse(FixtureApi.HomeId, "Aurora", null);
        var away = new TeamResponse(FixtureApi.AwayId, "Estrela", null);
        var games = results.Select((result, day) => new MatchResponse(Guid.NewGuid(), FixtureApi.EditionId,
            FixtureApi.PhaseId, FixtureApi.RoundId, home, away, DateTimeOffset.UnixEpoch.AddDays(day),
            null, null, "Finished", result == 'V' ? 1 : 0, result == 'D' ? 1 : 0, 1)).ToArray();
        var wins = results.Count(x => x == 'V');
        var losses = results.Count(x => x == 'D');
        fixture.Api.Overview = new([new(new(FixtureApi.PhaseId, "Fase", 1), games, [], [])],
            [new(home, 1, null, games.Length, wins, games.Length - wins - losses, losses, wins, losses)]);
        using var client = fixture.CreateClient();
        var html = await client.GetStringAsync("/estatisticas/sem-vitoria");
        html.ShouldContain($"<td class=\"numeric strong\">{expected}</td>");
    }

    [Fact]
    public async Task Campaigns_and_streaks_use_confirmed_results_and_skip_ambiguous_dates()
    {
        await using var fixture = new PortalFixture();
        var home = new TeamResponse(FixtureApi.HomeId, "Aurora", null);
        var away = new TeamResponse(FixtureApi.AwayId, "Estrela", null);
        var date = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        MatchResponse Match(int day, int homeScore, int awayScore) => new(Guid.NewGuid(), FixtureApi.EditionId,
            FixtureApi.PhaseId, FixtureApi.RoundId, home, away, date.AddDays(day), null, null, "Finished", homeScore, awayScore, 1);
        var games = new[] { Match(0, 2, 0), Match(1, 1, 1), Match(2, 0, 1) };
        var phase = new PhaseTableResponse(new(FixtureApi.PhaseId, "Fase", 1), games, [], []);
        fixture.Api.Overview = new([phase], [new(home, 1, null, 3, 1, 1, 1, 3, 2), new(away, 2, null, 3, 1, 1, 1, 2, 3)]);
        using var client = fixture.CreateClient();
        var ranking = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas"));
        ranking.ShouldContain("<abbr title=\"Pontos\">PTS</abbr>");
        ranking.ShouldContain("<td class=\"numeric strong\">4</td>");
        var cleanSheets = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/sem-sofrer?busca=Aurora"));
        cleanSheets.ShouldContain("1 jogos");
        cleanSheets.ShouldNotContain(">Estrela</a>");
        foreach (var category in new[] { "ataques", "defesas", "sem-sofrer" })
        {
            var html = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/" + category + "?busca=Aurora"));
            foreach (var header in new[] { "Jogos", "Vitórias", "Empates", "Derrotas" })
                html.ShouldContain($"<abbr title=\"{header}\">{header[0]}</abbr>");
            html.ShouldContain("<td class=\"numeric\">3</td><td class=\"numeric\">1</td><td class=\"numeric\">1</td><td class=\"numeric\">1</td>");
            html.ShouldNotContain("<th>Detalhes</th>");
            if (category == "ataques")
            {
                html.ShouldContain("<abbr title=\"Gols marcados\">GP</abbr>");
                Regex.IsMatch(html, "<td class=\"numeric\">1</td>\\s*<td class=\"numeric\">3</td>").ShouldBeTrue();
            }
            if (category == "defesas")
            {
                html.ShouldContain("<abbr title=\"Gols sofridos\">GC</abbr>");
                Regex.IsMatch(html, "<td class=\"numeric\">1</td>\\s*<td class=\"numeric\">2</td>").ShouldBeTrue();
            }
        }
        var streaks = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/invencibilidade"));
        streaks.ShouldContain("<th class=\"numeric\">Sequência invicta (jogos)</th>");
        streaks.ShouldContain("<td class=\"numeric\">3</td><td class=\"numeric\">1</td><td class=\"numeric\">1</td><td class=\"numeric\">1</td><td class=\"numeric strong\">2</td>");
        Regex.Matches(streaks, "<table").Count.ShouldBe(1);
        streaks.ShouldNotContain("Menores sequências");
        fixture.Api.Overview = new([phase with { Matches = [Match(0, 0, 1), Match(1, 1, 1), Match(2, 0, 1)] }],
            [new(home, 1, null, 3, 0, 1, 2, 1, 3)]);
        (await client.GetStringAsync("/estatisticas/invencibilidade")).ShouldContain("<td class=\"numeric strong\">0</td>");
        (await client.GetStringAsync("/estatisticas/sem-vitoria")).ShouldContain("<td class=\"numeric strong\">3</td>");
        fixture.Api.Overview = new([phase with { Matches = [Match(0, 1, 0), Match(1, 0, 1), Match(2, 1, 1), Match(3, 0, 0)] }],
            [new(home, 1, null, 4, 1, 2, 1, 2, 2)]);
        (await client.GetStringAsync("/estatisticas/invencibilidade")).ShouldContain("<td class=\"numeric strong\">1</td>");
        (await client.GetStringAsync("/estatisticas/sem-vitoria")).ShouldContain("<td class=\"numeric strong\">3</td>");
        fixture.Api.Overview = new([phase with { Matches = [games[0] with { ScheduledAt = null }, games[1]] }],
            [new(home, 1, null, 2, 1, 1, 0, 3, 1)]);
        var unknown = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/invencibilidade"));
        unknown.ShouldContain("Nenhum registro encontrado");
    }

    [Fact]
    public async Task Campaign_grid_orders_by_points_goals_then_goal_difference_and_shows_team_badges()
    {
        await using var fixture = new PortalFixture();
        TeamResponse Team(string name) => new(Guid.NewGuid(), name, null);
        var a = Team("A");
        var b = Team("B");
        var c = Team("C");
        var d = Team("D");
        fixture.Api.Overview = new([], [
            new(a, null, null, 3, 1, 0, 2, 5, 1),
            new(b, null, null, 3, 1, 0, 2, 6, 5),
            new(c, null, null, 3, 1, 0, 2, 6, 2),
            new(d, null, null, 3, 2, 0, 1, 1, 8)
        ]);
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas"));
        var rows = Regex.Matches(Regex.Match(html, @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>").Select(x => x.Value).ToArray();
        rows.Length.ShouldBe(4);
        foreach (var (index, team) in new[] { d, c, b, a }.Select((team, index) => (index, team)))
        {
            rows[index].ShouldContain($"/imagens/teams/{team.Id:D}?editionId={FixtureApi.EditionId:D}");
            rows[index].ShouldContain($">{team.Name}</a>");
            rows[index].ShouldContain($"{index + 1}º");
            Regex.Matches(rows[index], "<td").Count.ShouldBe(11);
        }
    }

    [Fact]
    public async Task Cup_rankings_count_scores_once_registered_scorers_and_deduplicated_discipline()
    {
        await using var fixture = new PortalFixture();
        var team = new TeamResponse(FixtureApi.HomeId, "Aurora", null);
        var other = new TeamResponse(FixtureApi.AwayId, "Estrela", null);
        var finished = new MatchResponse(FixtureApi.MatchId, FixtureApi.EditionId, FixtureApi.PhaseId, FixtureApi.RoundId,
            team, other, DateTimeOffset.UtcNow, null, null, "Finished", 3, 2, 1, 5, 4);
        var phase = new PhaseTableResponse(new(FixtureApi.PhaseId, "Fase", 1),
            [finished, finished with { Id = Guid.NewGuid(), Status = "Scheduled" }, finished with { Id = Guid.NewGuid(), HomeScore = null }], [], []);
        fixture.Api.Overview = new([phase, phase], []);
        fixture.Api.MatchRows = phase.Matches.ToArray();
        var first = new PlayerResponse(FixtureApi.PlayerId, "ana-silva", "Ana", null);
        var second = new PlayerResponse(Guid.NewGuid(), "ana-silva", "Ana Silva", null);
        var third = new PlayerResponse(Guid.NewGuid(), "", "Caio", null);
        fixture.Api.PlayerStatisticsRows =
        [
            new(first, new(3, 1, 0, 1, 0, 0)),
            new(second, new(2, 0, 1, 1, 0, 0)),
            new(third, new(0, 0, 0, 1, 0, 0))
        ];
        var registration = new RosterPlayerResponse(first, first.Name, null, null, DateTimeOffset.UtcNow, null, null, new(4, 1));
        fixture.Api.RosterPlayers = [registration, registration];
        fixture.Api.AwayRosterPlayers = [registration];
        using var client = fixture.CreateClient();
        var goals = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/copas-gols"));
        goals.ShouldContain("5 gols");
        goals.ShouldContain("<abbr title=\"Jogos finalizados\">J</abbr>");
        goals.ShouldContain("<td class=\"numeric\">2</td>");
        goals.ShouldNotContain("<th>Detalhes</th>");
        var scorers = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/copas-artilheiros"));
        scorers.ShouldContain("1 jogador de 2 (50,0%)");
        scorers.ShouldNotContain("<th>Detalhes</th>");
        var cards = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/copas-cartoes"));
        cards.ShouldContain("<abbr title=\"Cartões amarelos\">CA</abbr>");
        cards.ShouldContain("<abbr title=\"Cartões vermelhos\">CV</abbr>");
        cards.ShouldContain("<td class=\"numeric\">4</td><td class=\"numeric\">2</td>");
        cards.ShouldContain("6 cartões");
        cards.ShouldContain("1º");
    }

    [Fact]
    public async Task Cup_card_ranking_includes_and_sorts_all_editions()
    {
        await using var fixture = new PortalFixture();
        var first = new PlayerResponse(FixtureApi.PlayerId, "", "Ana", null);
        var previous = new PlayerResponse(Guid.NewGuid(), "", "Bia", null);
        fixture.Api.PlayerStatisticsRows = [new(first, new(0, 2, 0, 0, 0, 0))];
        fixture.Api.PreviousEditionPlayerStatisticsRows = [new(previous, new(0, 4, 1, 0, 0, 0))];
        fixture.Api.RosterPlayers = [];
        using var client = fixture.CreateClient();
        var cards = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/copas-cartoes"));
        var rows = Regex.Match(cards, @"<tbody>[\s\S]*?</tbody>").Value;
        rows.ShouldContain("Copa Anterior · 2025");
        rows.ShouldContain("Copa de Teste · 2026");
        rows.IndexOf("5 cartões", StringComparison.Ordinal).ShouldBeLessThan(rows.IndexOf("2 cartões", StringComparison.Ordinal));
        var filtered = WebUtility.HtmlDecode(await client.GetStringAsync($"/estatisticas/copas-cartoes?edicao={FixtureApi.PreviousEditionId:D}"));
        var filteredRows = Regex.Match(filtered, @"<tbody>[\s\S]*?</tbody>").Value;
        filteredRows.ShouldContain("Copa Anterior · 2025");
        filteredRows.ShouldNotContain("Copa de Teste · 2026");
    }

    [Fact]
    public async Task Scorers_and_cards_are_attributed_to_the_team_and_tied_edition_leaders_are_preserved()
    {
        await using var fixture = new PortalFixture();
        fixture.Api.RosterPlayers = [];
        MatchPlayerResponse Player(string name, int goals, int yellow, int red) =>
            new(null, name, FixtureApi.HomeId, goals, yellow, red, 1, true, Guid.NewGuid());
        fixture.Api.MatchPlayers = [Player("Ana", 5, 1, 0), Player("Bia", 4, 0, 1), Player("Caio", 2, 1, 0)];
        fixture.Api.PlayerStatisticsRows =
        [
            new(new(Guid.NewGuid(), "", "Ana", null), new(5, 2, 0, 1, 0, 0)),
            new(new(Guid.NewGuid(), "", "Bia", null), new(5, 0, 1, 1, 0, 0)),
            new(new(Guid.NewGuid(), "", "Caio", null), new(2, 0, 0, 1, 0, 0))
        ];
        using var client = fixture.CreateClient();
        var duo = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/duplas"));
        duo.ShouldContain("<th>Jogador 1</th><th class=\"numeric\" data-card-label=\"Gols\"><abbr title=\"Gols do jogador 1\">G1</abbr></th>");
        Regex.IsMatch(duo, "<td>Ana</td>\\s*<td class=\"numeric\">5</td>\\s*<td>Bia</td>\\s*<td class=\"numeric\">4</td>").ShouldBeTrue();
        duo.ShouldNotContain("<th>Detalhes</th>");
        duo.ShouldContain("9 gols");
        var trio = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/trios"));
        trio.ShouldContain("<th>Jogador 3</th><th class=\"numeric\" data-card-label=\"Gols\"><abbr title=\"Gols do jogador 3\">G3</abbr></th>");
        Regex.IsMatch(trio, "<td>Caio</td>\\s*<td class=\"numeric\">2</td>").ShouldBeTrue();
        trio.ShouldNotContain("<th>Detalhes</th>");
        trio.ShouldContain("11 gols");
        var cards = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/cartoes-equipes"));
        cards.ShouldContain("<td class=\"numeric\">2</td><td class=\"numeric\">1</td>");
        cards.ShouldNotContain("99 amarelos");
        var scorers = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/artilheiros"));
        Regex.IsMatch(scorers, @">Ana</span>\s*</td>").ShouldBeTrue();
        Regex.IsMatch(scorers, @">Bia</span>\s*</td>").ShouldBeTrue();
        scorers.ShouldNotContain(">Caio</span>");
        scorers.ShouldNotContain("<th>Detalhes</th>");
        var playerCards = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/cartoes-jogadores"));
        playerCards.ShouldContain("<td class=\"numeric\">2</td><td class=\"numeric\">0</td>");
    }

    [Fact]
    public async Task Team_cards_use_edition_totals_once_and_do_not_assign_ambiguous_transfer_totals()
    {
        await using var fixture = new PortalFixture();
        RosterPlayerResponse Registration(Guid sourceId, long yellow, long red) =>
            new(new(sourceId, "", "Jogador", null), "Jogador", null, null, DateTimeOffset.UtcNow, null,
                null, new(yellow, red));
        var single = Guid.NewGuid();
        var transfer = Guid.NewGuid();
        var singleRegistration = Registration(single, 4, 1);
        var transferRegistration = Registration(transfer, 5, 1);
        fixture.Api.RosterPlayers = [singleRegistration, singleRegistration, transferRegistration];
        fixture.Api.AwayRosterPlayers = [transferRegistration];
        fixture.Api.MatchPlayers =
        [
            new(null, "Único", FixtureApi.HomeId, 0, 1, 0, 1, true, single),
            new(null, "Transferido", FixtureApi.HomeId, 0, 1, 0, 1, true, transfer),
            new(null, "Transferido", FixtureApi.AwayId, 0, 2, 0, 1, true, transfer)
        ];
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/cartoes-equipes"));
        var rows = Regex.Matches(Regex.Match(html, @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>")
            .Select(x => x.Value).ToArray();
        var home = rows.Single(x => x.Contains(FixtureApi.HomeId.ToString("D"), StringComparison.Ordinal));
        var away = rows.Single(x => x.Contains(FixtureApi.AwayId.ToString("D"), StringComparison.Ordinal));
        home.ShouldContain("<td class=\"numeric\">5</td><td class=\"numeric\">1</td>");
        away.ShouldContain("<td class=\"numeric\">2</td><td class=\"numeric\">0</td>");
        home.ShouldContain("Parcial: atribuição incerta");
        away.ShouldContain("Parcial: atribuição incerta");
    }

    [Fact]
    public async Task Team_cards_do_not_double_count_sheets_without_source_identifiers()
    {
        await using var fixture = new PortalFixture();
        fixture.Api.MatchPlayers = [new(FixtureApi.PlayerId, "Jogador", FixtureApi.HomeId, 0, 1, 0, 1, true)];
        fixture.Api.RosterDiscipline = new(4, 1);
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/cartoes-equipes"));
        var row = Regex.Matches(Regex.Match(html, @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>")
            .Select(x => x.Value).Single(x => x.Contains(FixtureApi.HomeId.ToString("D"), StringComparison.Ordinal));
        row.ShouldContain("<td class=\"numeric\">1</td><td class=\"numeric\">0</td>");
        row.ShouldContain("Parcial: atribuição incerta");
    }

    [Fact]
    public async Task Player_cards_merge_linked_identities_across_editions_and_keep_unlinked_rows_per_edition()
    {
        await using var fixture = new PortalFixture();
        var identity = new PlayerResponse(FixtureApi.PlayerId, "nome-unificado", "Nome Unificado", null);
        fixture.Api.PlayerList = [identity];
        PlayerStatisticsResponse Cards(string slug, string name, long yellow, long red) =>
            new(new(Guid.NewGuid(), slug, name, null), new(0, yellow, red, 1, 0, 0));
        fixture.Api.PlayerStatisticsRows = [Cards(identity.Slug, "Apelido Atual", 2, 1), Cards("", "Sem União", 1, 0)];
        fixture.Api.PreviousEditionPlayerStatisticsRows = [Cards(identity.Slug, "Apelido Antigo", 3, 0), Cards("", "Sem União", 4, 0)];
        using var client = fixture.CreateClient();
        string[] Rows(string html) => Regex.Matches(Regex.Match(html, @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>")
            .Select(x => x.Value).ToArray();
        var rows = Rows(WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/cartoes-jogadores")));
        rows.Length.ShouldBe(3);
        var linked = rows.Single(x => x.Contains("Nome Unificado", StringComparison.Ordinal));
        rows[0].ShouldBe(linked);
        linked.ShouldContain("href=\"/wiki/jogadores/nome-unificado\"");
        Regex.IsMatch(linked, "<td class=\"numeric\">2</td>\\s*<td class=\"numeric\">5</td><td class=\"numeric\">1</td>").ShouldBeTrue();
        linked.ShouldContain($"/imagens/players/{FixtureApi.PlayerId:D}\"");
        linked.ShouldContain("6 cartões");
        linked.ShouldContain("data-search=\"Copa de Teste · 2026 Copa Anterior · 2025\"");
        linked.ShouldContain(">2 copas</span>");
        linked.ShouldNotContain("/imagens/editions/");
        var unlinked = rows.Where(x => x.Contains("Sem União", StringComparison.Ordinal)).ToArray();
        unlinked.Length.ShouldBe(2);
        unlinked[0].ShouldContain("Copa Anterior · 2025");
        Regex.IsMatch(unlinked[0], "<td class=\"numeric\">1</td>\\s*<td class=\"numeric\">4</td><td class=\"numeric\">0</td>").ShouldBeTrue();
        unlinked[0].ShouldContain($"?editionId={FixtureApi.PreviousEditionId:D}\"");
        unlinked[0].ShouldContain("/imagens/sourceplayers/");
        unlinked[1].ShouldContain("Copa de Teste · 2026");
        foreach (var search in new[] { "Apelido Antigo", "Copa Anterior" })
            Rows(WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/cartoes-jogadores?busca=" + Uri.EscapeDataString(search))))
                .ShouldContain(x => x.Contains("Nome Unificado", StringComparison.Ordinal));
        var single = Rows(WebUtility.HtmlDecode(await client.GetStringAsync($"/estatisticas/cartoes-jogadores?edicao={FixtureApi.PreviousEditionId:D}")));
        single.Length.ShouldBe(2);
        var filtered = single.Single(x => x.Contains("Nome Unificado", StringComparison.Ordinal));
        filtered.ShouldContain("<td class=\"numeric\">3</td><td class=\"numeric\">0</td>");
        filtered.ShouldContain($"/imagens/editions/{FixtureApi.PreviousEditionId:D}");
    }

    [Theory]
    [InlineData("vitorias-primeira-fase", "First")]
    [InlineData("vitorias-segunda-fase", "Knockout")]
    public async Task Phase_rankings_show_sortable_rates_keep_losses_and_forward_the_edition(string category, string phase)
    {
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "Copa", 2026, 2, "Archived", "UTC", null, null);
        fixture.Api.PlayerResultsRows =
        [
            new(new(Guid.NewGuid(), "", "Caio", null), new(2, 0, 0, 2), [edition]),
            new(new(Guid.NewGuid(), "ana", "Ana", null), new(3, 1, 1, 1), [edition]),
            new(new(Guid.NewGuid(), "bia", "Bia", null), new(1, 1, 0, 0), [edition])
        ];
        using var client = fixture.CreateClient();
        var path = $"/estatisticas/{category}?edicao={edition.Id:D}";
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        fixture.Api.Requests.ShouldContain(x => x.StartsWith("/api/v1/players/results?", StringComparison.Ordinal) &&
            x.Contains($"phase={phase}", StringComparison.Ordinal) && x.Contains($"editionId={edition.Id:D}", StringComparison.Ordinal));
        html.ShouldContain("% de vitórias");
        html.ShouldContain("% de derrotas");
        var rows = Regex.Matches(Regex.Match(html, @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>");
        rows.Count.ShouldBe(3);
        rows[0].Value.ShouldContain("/wiki/jogadores/bia");
        rows[1].Value.ShouldContain("/wiki/jogadores/ana");
        Regex.Matches(rows[1].Value, """data-order="33\.3+">33,3%</td>""").Count.ShouldBe(2);
        rows[2].Value.ShouldContain("/imagens/sourceplayers/");
        rows[2].Value.ShouldContain(">0,0%</td>");
        rows[2].Value.ShouldContain(">100,0%</td>");
        var filtered = await client.GetStringAsync(path + "&busca=ana");
        filtered.ShouldContain("/wiki/jogadores/ana");
        filtered.ShouldNotContain("/wiki/jogadores/bia");
    }

    [Fact]
    public async Task Player_result_rankings_order_wins_losses_and_point_rate_with_a_minimum_of_games()
    {
        await using var fixture = new PortalFixture();
        var current = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "Copa de Teste", 2026, 2, "Active", "America/Sao_Paulo", null, null);
        var previous = current with { Id = FixtureApi.PreviousEditionId, Slug = FixtureApi.PreviousSlug, Name = "Copa Anterior", Year = 2025 };
        PlayerResultsRankingResponse Row(string name, string slug, long played, int wins, int draws, int losses, params EditionResponse[] editions) =>
            new(new(Guid.NewGuid(), slug, name, null), new(played, wins, draws, losses), editions);
        fixture.Api.PlayerResultsRows =
        [
            Row("Ana", "ana", 12, 8, 2, 2, current, previous) with { UnbeatenStreak = 4, WinlessStreak = 3 },
            Row("Bia", "", 6, 5, 0, 1, current) with { UnbeatenStreak = 5, WinlessStreak = 1 }, Row("Caio", "", 4, 4, 0, 0, current),
            Row("Duda", "duda", 10, 0, 1, 9, previous), Row("Eva", "", 8, 5, 1, 2, current), Row("Sem placar", "", 3, 0, 0, 0, current)
        ];
        using var client = fixture.CreateClient();
        var names = new[] { "Ana", "Bia", "Caio", "Duda", "Eva", "Sem placar" };
        async Task<string[]> Rows(string path) => Regex.Matches(Regex.Match(WebUtility.HtmlDecode(await client.GetStringAsync(path)),
            @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>").Select(x => x.Value).ToArray();
        string[] Order(string[] rows) => rows.Select(row => names.Single(name => Regex.IsMatch(row, $@">\s*{name}\s*</(a|span)>"))).ToArray();
        var wins = await Rows("/estatisticas/vitorias");
        Order(wins).ShouldBe(["Ana", "Bia", "Eva", "Caio"]);
        wins[0].ShouldContain("href=\"/wiki/jogadores/ana\"");
        wins[0].ShouldContain(">2 copas</span>");
        Regex.IsMatch(wins[0], "<td class=\"numeric\">12</td>\\s*<td class=\"numeric\">8</td><td class=\"numeric\">2</td><td class=\"numeric\">2</td>").ShouldBeTrue();
        wins[0].ShouldContain("8 vitórias");
        wins[1].ShouldContain($"/imagens/editions/{FixtureApi.EditionId:D}");
        wins[1].ShouldContain("/imagens/sourceplayers/");
        Order(await Rows("/estatisticas/derrotas")).ShouldBe(["Duda", "Eva", "Ana", "Bia"]);
        Order(await Rows("/estatisticas/invencibilidade-jogadores")).ShouldBe(["Bia", "Ana"]);
        var winless = await Rows("/estatisticas/sem-vitoria-jogadores");
        Order(winless).ShouldBe(["Ana", "Bia"]);
        winless[0].ShouldContain("3 jogos");
        winless[1].ShouldContain("1 jogo");
        fixture.Api.Requests.Count(x => x.Contains("includeStreaks=true", StringComparison.Ordinal)).ShouldBe(2);
        var rate = await Rows("/estatisticas/aproveitamento");
        Order(rate).ShouldBe(["Bia", "Ana", "Eva", "Duda"]);
        rate.Select(row => Regex.Match(row, @"[\d,]+%").Value).ShouldBe(["83,3%", "72,2%", "66,7%", "3,3%"]);
        Order(await Rows($"/estatisticas/aproveitamento?edicao={FixtureApi.PreviousEditionId:D}")).ShouldBe(["Ana", "Duda"]);
        fixture.Api.Requests.ShouldContain(x => x.StartsWith("/api/v1/players/results?", StringComparison.Ordinal) &&
            x.Contains("pageSize=100", StringComparison.Ordinal) && x.Contains($"editionId={FixtureApi.PreviousEditionId:D}", StringComparison.Ordinal));
        fixture.Api.Requests.ShouldNotContain(x => x.Contains("/overview", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Player_goal_rankings_order_totals_and_hat_tricks_and_show_the_average_only_with_confirmed_games()
    {
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "Copa de Teste", 2026, 2, "Active", "America/Sao_Paulo", null, null);
        PlayerResultsRankingResponse Row(string name, string slug, long played, long goals, int hatTricks) =>
            new(new(Guid.NewGuid(), slug, name, null), new(played, 0, 0, 0), [edition], goals, hatTricks);
        fixture.Api.PlayerResultsRows = [Row("Ana", "ana", 12, 20, 2), Row("Bia", "", 6, 20, 1), Row("Caio", "", 9, 0, 0), Row("Duda", "", 5, 9, 2), Row("Eva", "", 0, 3, 1)];
        using var client = fixture.CreateClient();
        var names = new[] { "Ana", "Bia", "Caio", "Duda", "Eva" };
        async Task<string[]> Rows(string path) => Regex.Matches(Regex.Match(WebUtility.HtmlDecode(await client.GetStringAsync(path)),
            @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>").Select(x => x.Value).ToArray();
        string[] Order(string[] rows) => rows.Select(row => names.Single(name => Regex.IsMatch(row, $@">\s*{name}\s*</(a|span)>"))).ToArray();
        var goals = await Rows("/estatisticas/gols");
        Order(goals).ShouldBe(["Bia", "Ana", "Duda", "Eva"]);
        Regex.IsMatch(goals[0], "<td class=\"numeric\">6</td>\\s*<td class=\"numeric\">3,33</td>").ShouldBeTrue();
        goals[0].ShouldContain("20 gols");
        Regex.IsMatch(goals[3], "<td class=\"numeric\">0</td>\\s*<td class=\"numeric\">—</td>").ShouldBeTrue();
        var hatTricks = await Rows("/estatisticas/hat-tricks");
        Order(hatTricks).ShouldBe(["Ana", "Duda", "Bia", "Eva"]);
        Regex.IsMatch(hatTricks[0], "<td class=\"numeric\">12</td>\\s*<td class=\"numeric\">20</td>").ShouldBeTrue();
        hatTricks[0].ShouldContain("2 hat-tricks");
        hatTricks[2].ShouldContain("1 hat-trick<");
    }

    [Fact]
    public async Task Goalkeeper_rankings_sort_goals_conceded_per_scored_game_then_total_goals()
    {
        await using var fixture = new PortalFixture();
        fixture.Api.PreviousEditionMatchRows = [];
        var current = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "Copa de Teste", 2026, 2, "Active", "UTC", null, null);
        var previous = current with { Id = FixtureApi.PreviousEditionId, Slug = FixtureApi.PreviousSlug, Name = "Copa Anterior", Year = 2025 };
        GoalkeeperRankingResponse Row(string name, string slug, long games, long scored, long clean, long conceded, long goals, params EditionResponse[] editions) =>
            new(new(Guid.NewGuid(), slug, name, null), new(editions, games, scored, clean, conceded, goals));
        fixture.Api.GoalkeeperRows =
        [
            Row("Ana", "ana", 9, 6, 5, 4, 3, current, previous),
            Row("Bia", "", 4, 4, 3, 2, 5, current),
            Row("Caio", "caio", 2, 2, 2, 0, 1, current),
            Row("Duda", "", 3, 3, 2, 1, 2, previous),
            Row("Eva", "", 0, 0, 0, 0, 4, current),
            Row("Fia", "", 2, 2, 1, 1, 0, current),
            Row("Gui", "", 100, 100, 67, 33, 0, current),
            Row("Sem gols", "", 0, 0, 0, 0, 0, current)
        ];
        using var client = fixture.CreateClient();
        var names = new[] { "Ana", "Bia", "Caio", "Duda", "Eva", "Fia", "Gui", "Sem gols" };
        async Task<string[]> Rows(string path) => Regex.Matches(Regex.Match(WebUtility.HtmlDecode(await client.GetStringAsync(path)),
            @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>").Select(x => x.Value).ToArray();
        string[] Order(string[] rows) => rows.Select(row => names.Single(name => Regex.IsMatch(row, $@">\s*{name}\s*</(a|span)>"))).ToArray();

        var defense = await Rows("/estatisticas/goleiros-menos-vazados");
        Order(defense).ShouldBe(["Caio", "Gui", "Duda", "Fia", "Bia", "Ana"]);
        defense.Select(row => Regex.Match(row, """<td class="numeric strong" data-order="[^"]+">([^<]+)</td>""").Groups[1].Value)
            .ShouldBe(["0,00", "0,33", "0,33", "0,50", "0,50", "0,67"]);
        defense[3].ShouldContain("<td class=\"numeric\">1</td>");
        defense[4].ShouldContain("<td class=\"numeric\">2</td>");
        defense[5].ShouldContain("href=\"/wiki/jogadores/ana\"");
        defense[5].ShouldContain(">2 copas</span>");
        defense[4].ShouldContain("/imagens/sourceplayers/");
        defense[4].ShouldContain($"?editionId={FixtureApi.EditionId:D}");
        var defenseHtml = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleiros-menos-vazados"));
        defenseHtml.ShouldContain("Média de gols sofridos por jogo");
        defenseHtml.ShouldNotContain("Percentual de jogos sem sofrer gols");

        var scorers = await Rows("/estatisticas/goleiros-artilheiros");
        Order(scorers).ShouldBe(["Bia", "Eva", "Ana", "Duda", "Caio"]);
        scorers[1].ShouldContain("<td class=\"numeric\">0</td>");
        scorers[1].ShouldContain("4 gols");
        Order(await Rows($"/estatisticas/goleiros-menos-vazados?edicao={FixtureApi.PreviousEditionId:D}"))
            .ShouldBe(["Duda", "Ana"]);
        fixture.Api.Requests.ShouldContain(x => x.StartsWith("/api/v1/players/goalkeepers?", StringComparison.Ordinal) &&
            x.Contains("pageSize=100", StringComparison.Ordinal) && x.Contains($"editionId={FixtureApi.PreviousEditionId:D}", StringComparison.Ordinal));
        fixture.Api.Requests.ShouldNotContain(x => x.Contains("/overview", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Goalkeeper_rankings_collect_every_api_page_before_sorting()
    {
        await using var fixture = new PortalFixture();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.Empty, FixtureApi.Slug, "Copa de Teste", 2026, 2, "Active", "UTC", null, null);
        fixture.Api.GoalkeeperRows = Enumerable.Range(1, 100)
            .Select(i => new GoalkeeperRankingResponse(new(Guid.NewGuid(), "", $"Goleiro {i}", null),
                new([edition], 2, 2, 1, 1, 0)))
            .Append(new(new(Guid.NewGuid(), "", "Destaque da última página", null), new([edition], 1, 1, 1, 0, 5)))
            .ToArray();
        using var client = fixture.CreateClient();

        var defense = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleiros-menos-vazados"));
        var firstDefenseRow = Regex.Match(Regex.Match(defense, @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>").Value;
        firstDefenseRow.ShouldContain("Destaque da última página");
        var scorers = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/goleiros-artilheiros"));
        var firstScorerRow = Regex.Match(Regex.Match(scorers, @"<tbody>[\s\S]*?</tbody>").Value, @"<tr>[\s\S]*?</tr>").Value;
        firstScorerRow.ShouldContain("Destaque da última página");
        firstScorerRow.ShouldContain("5 gols");
        fixture.Api.Requests.Count(x => x.StartsWith("/api/v1/players/goalkeepers?", StringComparison.Ordinal) &&
            x.Contains("page=2", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public async Task Linked_players_use_unified_names_and_unlinked_players_keep_their_edition_names()
    {
        await using var fixture = new PortalFixture();
        var identity = new PlayerResponse(FixtureApi.PlayerId, "nome-unificado", "Nome Unificado", null);
        fixture.Api.PlayerList = [identity];
        var source = Guid.NewGuid();
        fixture.Api.PlayerStatisticsRows =
        [
            new(new(source, identity.Slug, "Apelido Antigo", null), new(5, 2, 0, 1, 0, 0)),
            new(new(Guid.NewGuid(), "", "Sem União", null), new(5, 1, 0, 1, 0, 0))
        ];
        fixture.Api.MatchPlayers =
        [
            new(identity.Id, "Apelido Antigo", FixtureApi.HomeId, 5, 0, 0, 1, true, source),
            new(null, "Sem União", FixtureApi.HomeId, 4, 0, 0, 1, true, Guid.NewGuid()),
            new(null, "Outro", FixtureApi.HomeId, 2, 0, 0, 1, true, Guid.NewGuid())
        ];
        using var client = fixture.CreateClient();
        foreach (var category in new[] { "artilheiros", "cartoes-jogadores", "duplas", "trios" })
        {
            var html = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/" + category));
            html.ShouldContain("Nome Unificado");
            html.ShouldContain("Sem União");
            html.ShouldNotContain("Apelido Antigo");
            var search = WebUtility.HtmlDecode(await client.GetStringAsync("/estatisticas/" + category + "?busca=Apelido"));
            search.ShouldContain("Nome Unificado");
        }
        var scorers = await client.GetStringAsync("/estatisticas/artilheiros");
        scorers.ShouldContain("href=\"/wiki/jogadores/nome-unificado\"");
    }
}
