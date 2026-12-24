using System.Net;
using Viw.Contracts.Catalog;

namespace Viw.Mvc.Tests;

public sealed class RaioXTests
{
    [Fact]
    public async Task Visibility_controls_both_menus_and_direct_links_without_restarting_the_portal()
    {
        using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        fixture.Api.HomePage = fixture.Api.HomePage with { RaioXEnabled = false };
        foreach (var url in new[] { "/", "/campeonatos" })
            (await client.GetStringAsync(url)).ShouldNotContain("href=\"/raio-x\"");
        foreach (var url in new[] { "/raio-x", $"/raio-x/jogadores/{FixtureApi.PlayerId}", $"/raio-x/cadastros/{FixtureApi.PlayerId}" })
        {
            using var response = await client.GetAsync(url);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
        fixture.Api.HomePage = fixture.Api.HomePage with { RaioXEnabled = true };
        (await client.GetStringAsync("/campeonatos")).Split("href=\"/raio-x\"").Length.ShouldBe(3);
        (await client.GetStringAsync("/raio-x")).ShouldContain("Maiores artilheiros");
    }

    [Fact]
    public async Task Gallery_links_ranked_players_and_unlinked_registrations_to_their_own_profiles()
    {
        using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        var edition = new EditionResponse(FixtureApi.EditionId, Guid.NewGuid(), FixtureApi.Slug, "Copa de Teste",
            2026, 2, "Archived", "America/Sao_Paulo", null, Guid.NewGuid());
        var scorer = new PlayerResponse(FixtureApi.PlayerId, "artilheiro", "Artilheiro Teste", null);
        var goalkeeper = new PlayerResponse(Guid.NewGuid(), "", "Goleiro Teste", null);
        var results = new PlayerResultsResponse(8, 5, 2, 1);
        fixture.Api.RaioXRanking = new([new(scorer, results, [edition], 14, 2)],
            [new(goalkeeper, new([edition], 9, 8, 4, 6, 1))]);
        var older = edition with { Id = Guid.NewGuid(), Name = "Copa Anterior", Year = 2025 };
        var active = edition with { Id = Guid.NewGuid(), Name = "Copa em Andamento", Year = 2027, Status = "Active" };
        fixture.Api.RaioXProfiles[$"/api/v1/raio-x/players/{scorer.Id:D}"] =
            new(scorer, results, 14, 2, 4, 7, null,
                [new(active, 0, 0), new(edition, 8, 14, 2, 0, 3), new(older, 3, 1, 0, 1, 1)],
                [], [], [new(goalkeeper, edition, 4)], [], true);
        fixture.Api.RaioXProfiles[$"/api/v1/raio-x/registrations/{goalkeeper.Id:D}"] =
            new(goalkeeper, results, 1, 0, 1, null, new(9, 8, 4, 6, 2, 1), [new(edition, 9, 1)],
                [], [], [], [new(scorer, null, 4)], false);

        var gallery = WebUtility.HtmlDecode(await client.GetStringAsync("/raio-x"));
        gallery.ShouldContain("Goleiros com mais jogos");
        gallery.ShouldContain("14 gols");
        gallery.ShouldContain("9 jogos");
        gallery.ShouldContain($"/imagens/players/{scorer.Id:D}");
        gallery.ShouldContain($"/imagens/sourceplayers/{goalkeeper.Id:D}");
        gallery.ShouldContain($"href=\"/raio-x/jogadores/{scorer.Id:D}\"");
        gallery.ShouldContain($"href=\"/raio-x/cadastros/{goalkeeper.Id:D}\"");

        var profile = WebUtility.HtmlDecode(await client.GetStringAsync($"/raio-x/jogadores/{scorer.Id:D}"));
        profile.ShouldContain("Hat-tricks");
        profile.ShouldContain("Maior invencibilidade");
        profile.ShouldContain($"/imagens/editions/{edition.Id:D}?cover=true");
        profile.ShouldContain("Há súmulas parciais");
        profile.ShouldContain("Goleiros enfrentados nos jogos em que marcou");
        profile.ShouldNotContain("Jogos sem sofrer gols");
        profile.ShouldContain("Evolução por campeonato");
        profile.ShouldContain("3º lugar");
        profile.ShouldContain("Campeão");
        profile.ShouldContain("Sem colocação final");
        profile.ShouldContain("Cartões registrados: 2 amarelos e 0 vermelhos.");
        profile.ShouldContain("Recorde de gols em uma edição.");
        profile.ShouldContain("2ª melhor campanha entre as colocações conhecidas.");
        var goalChart = profile.Split("Gols marcados por edição", StringSplitOptions.None)[1];
        goalChart.IndexOf("Copa Anterior", StringComparison.Ordinal)
            .ShouldBeLessThan(goalChart.IndexOf("Copa de Teste", StringComparison.Ordinal));
        var chapters = profile.Split("id=\"campeonatos-disputados\"", StringSplitOptions.None)[1];
        chapters.IndexOf($"id=\"raiox-edition-{older.Id}\"", StringComparison.Ordinal)
            .ShouldBeLessThan(chapters.IndexOf($"id=\"raiox-edition-{edition.Id}\"", StringComparison.Ordinal));
        chapters.ShouldContain($"/imagens/editions/{older.Id}\"");
        goalChart.ShouldContain($"href=\"#raiox-edition-{older.Id}\"");

        var keeper = WebUtility.HtmlDecode(await client.GetStringAsync($"/raio-x/cadastros/{goalkeeper.Id:D}"));
        keeper.ShouldContain("Jogos sem sofrer gols");
        keeper.ShouldContain("Quem mais marcou contra sua equipe");
        keeper.ShouldContain("0,75");
        keeper.ShouldContain("Histórico deste cadastro na edição.");
    }

    [Fact]
    public async Task Empty_rankings_and_missing_profiles_have_explicit_states()
    {
        using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/raio-x"));
        html.ShouldContain("Ainda não há registros para este ranking.");
        using var missing = await client.GetAsync($"/raio-x/jogadores/{Guid.NewGuid():D}");
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
