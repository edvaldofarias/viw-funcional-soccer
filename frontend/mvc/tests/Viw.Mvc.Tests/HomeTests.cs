using System.Net;
using System.Text.RegularExpressions;
using Viw.Contracts.Catalog;

namespace Viw.Mvc.Tests;

public sealed class HomeTests
{
    [Fact]
    public async Task Unavailable_publication_does_not_restore_hidden_contacts()
    {
        await using var fixture = new PortalFixture();
        fixture.Api.Fail = true;
        using var client = fixture.CreateClient();
        using var result = await client.GetAsync("/");
        result.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await result.Content.ReadAsStringAsync()).ShouldNotContain("wa.me");
    }

    [Fact]
    public async Task Changing_the_profile_invalidates_the_feed_and_does_not_show_sample_posts()
    {
        await using var fixture = new PortalFixture { InstagramToken = "test-token" };
        using var client = fixture.CreateClient();
        var original = await client.GetStringAsync("/");
        original.ShouldContain("Guto");
        fixture.Api.HomePage = HomeContent.Default with { Version = Guid.NewGuid(), Instagram = "outro" };
        var html = await client.GetStringAsync("/");
        fixture.Instagram.Requests.Count.ShouldBe(3);
        html.ShouldNotContain("instagram-preview");
        html.ShouldNotContain("Guto");
        html.ShouldContain("https://www.instagram.com/outro/");
    }

    [Fact]
    public async Task Missing_photo_returns_not_found()
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync($"/home/photos/{Guid.NewGuid()}");
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Disabled_home_redirects_before_requesting_instagram()
    {
        await using var fixture = new PortalFixture { InstagramToken = "test-token" };
        fixture.Api.HomePage = HomeContent.Default with { Enabled = false, Sections = [] };
        using var client = fixture.CreateClient(new() { AllowAutoRedirect = false });
        using var result = await client.GetAsync("/");
        result.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        result.Headers.Location!.OriginalString.ShouldBe("/campeonatos");
        fixture.Instagram.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Published_home_filters_cards_sections_and_corresponding_scenes()
    {
        await using var fixture = new PortalFixture { InstagramToken = "test-token" };
        fixture.Api.HomePage = HomeContent.Default with
        {
            Version = Guid.NewGuid(), Instagram = "outra_conta", Phone = "5511999999999", Message = "Oi & olá",
            Sections = HomeContent.Default.Sections.Select(s => s.Key switch
            {
                "hero" => s with { Title = "Vamos jogar", Cards = [new(false, "", "Segredo"), new(true, "", "TIME.")] },
                "gallery" or "fitness" or "cup" or "locations" => s with { Enabled = false },
                _ => s
            }).ToArray()
        };
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));
        html.ShouldContain("Vamos jogar");
        html.ShouldContain("TIME.");
        html.ShouldNotContain("Segredo");
        html.ShouldContain("https://wa.me/5511999999999?text=Oi%20%26%20ol%C3%A1");
        html.ShouldContain("https://www.instagram.com/outra_conta/");
        html.ShouldContain("@outra_conta");
        html.ShouldNotContain("class=\"coaches\"");
        html.ShouldNotContain("class=\"locations\"");
        html.ShouldNotContain("instagram-grid");
        html.ShouldNotContain("id=\"circuit\"");
        html.ShouldContain("id=\"passes\"");
        Regex.Matches(html, "class=\"training-scene\"").Count.ShouldBe(2);
        fixture.Instagram.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(6)]
    public async Task Published_units_and_teachers_use_their_own_data_and_photo_proxy(int count)
    {
        await using var fixture = new PortalFixture();
        var photo = Guid.NewGuid();
        fixture.Api.HomePage = HomeContent.Default with
        {
            Version = Guid.NewGuid(),
            Units = Enumerable.Range(1, count).Select(i =>
                new HomeUnit($"Arena {i}", "Recife", "PE", "Rua A", "50000-000", "Sexta: 14h às 15h30\r\nSob consulta", photo)).ToArray(),
            Teachers = [new(Guid.NewGuid(), "Pedro", "Professor da VIW", "Treinador", photo)]
        };
        using var client = fixture.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));
        html.ShouldNotContain("Santa Lídia");
        html.ShouldNotContain("Retratos e descrições ilustrativos");
        html.ShouldContain("Pedro");
        html.ShouldContain("Professor da VIW</p>");
        Regex.Matches(html, $"/home/photos/{photo}").Count.ShouldBe(count + 1);
        Regex.Matches(html, "Recife - PE").Count.ShouldBe(count);
        Regex.Matches(html, "14h às 15h30").Count.ShouldBe(count);
        Regex.Matches(html, "Sob consulta").Count.ShouldBe(count);
        Regex.Matches(html, "class=\"location-map\"").Count.ShouldBe(count > 0 ? 1 : 0);
        fixture.Api.HomePhoto = [255, 216, 255, 217];
        using var response = await client.GetAsync($"/home/photos/{photo}");
        response.Content.Headers.ContentType!.MediaType.ShouldBe("image/jpeg");
        (await response.Content.ReadAsByteArrayAsync()).ShouldBe(fixture.Api.HomePhoto);
        fixture.Api.Requests.ShouldContain($"/api/v1/home/photos/{photo}");
    }
}
