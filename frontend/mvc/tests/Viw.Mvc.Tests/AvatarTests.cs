using System.Net;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Viw.Mvc.Services;
using Viw.Mvc.TagHelpers;

namespace Viw.Mvc.Tests;

public sealed class AvatarTests
{
    [Fact]
    public async Task Wiki_batches_direct_links_and_preserves_the_local_route_for_missing_assets()
    {
        await using var fixture = new PortalFixture { UseR2 = true };
        fixture.Api.PlayerList = [new(FixtureApi.PlayerId, "leo", "Leo", null), new(FixtureApi.AwayId, "rui", "Rui", null)];
        fixture.Api.MediaLinks = ["https://media.test/leo.jpg?a=1&b=2", null];
        using var client = fixture.CreateClient();
        var html = await client.GetStringAsync("/wiki");

        fixture.Api.Requests.Count(x => x == "/api/media/links").ShouldBe(1);
        html.ShouldContain("src=\"https://media.test/leo.jpg?a=1&amp;b=2\"");
        html.ShouldNotContain($"src=\"/imagens/players/{FixtureApi.PlayerId}");
        html.ShouldContain($"data-media-original=\"/imagens/players/{FixtureApi.PlayerId}?original=true\"");
        html.ShouldContain($"src=\"/imagens/players/{FixtureApi.AwayId}\"");
    }

    [Fact]
    public async Task Gzip_compresses_public_html_but_not_the_profile_with_antiforgery_forms()
    {
        await using var fixture = new PortalFixture();
        using var client = fixture.CreateClient();
        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip");
        using var list = await client.GetAsync("/wiki");
        list.Content.Headers.ContentEncoding.ShouldContain("gzip");
        using var profile = await client.GetAsync("/wiki/jogadores/leo-reis");
        profile.StatusCode.ShouldBe(HttpStatusCode.OK);
        profile.Content.Headers.ContentEncoding.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("players")]
    [InlineData("sourceplayers")]
    [InlineData("teams")]
    [InlineData("editions")]
    public void Media_avatars_preserve_real_images_and_declare_private_gray_fallback(string kind)
    {
        // Arrange
        var id = Guid.NewGuid();
        var helper = new AvatarTagHelper { EntityId = id, Kind = kind, Name = "Nome reservado" };
        var context = new TagHelperContext(new TagHelperAttributeList(), new Dictionary<object, object>(), "test");
        var output = new TagHelperOutput("viw-avatar", new TagHelperAttributeList(),
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        // Act
        helper.Process(context, output);
        var html = WebUtility.HtmlDecode(output.Content.GetContent());
        // Assert
        html.ShouldContain($"src=\"/imagens/{kind}/{id}\"");
        html.ShouldContain($"data-media-placeholder=\"{PortalFormat.PlaceholderAvatar}\"");
        html.ShouldContain("referrerpolicy=\"no-referrer\"");
    }

    [Fact]
    public void Avatar_without_a_media_identifier_uses_placehold_instead_of_a_local_image()
    {
        // Arrange
        var helper = new AvatarTagHelper { Name = "Nome reservado" };
        var context = new TagHelperContext(new TagHelperAttributeList(), new Dictionary<object, object>(), "test");
        var output = new TagHelperOutput("viw-avatar", new TagHelperAttributeList(),
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        // Act
        helper.Process(context, output);
        var html = WebUtility.HtmlDecode(output.Content.GetContent());
        // Assert
        html.ShouldContain($"src=\"{PortalFormat.PlaceholderAvatar}\"");
        html.ShouldNotContain("Nome reservado");
    }
}
