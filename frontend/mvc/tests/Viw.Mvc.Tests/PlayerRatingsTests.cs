using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Viw.Contracts.Catalog;

namespace Viw.Mvc.Tests;

public sealed class PlayerRatingsTests
{
    private const string Profile = "/wiki/jogadores/leo-reis";
    private static readonly string Player = $"/wiki/jogadores/{FixtureApi.PlayerId:D}";
    private static string Token(string html) =>
        Regex.Match(html, """name="__RequestVerificationToken"[^>]*value="([^"]+)""").Groups[1].Value;
    private static string RatingForm(string html) =>
        Regex.Match(html, """<form[^>]*class="rating-form"[\s\S]*?</form>""").Value;

    [Fact]
    public async Task Google_login_uses_the_verified_account_and_allows_editing_zero_without_exposing_votes_after_logout()
    {
        await using var portal = new PortalFixture();
        var ratings = new RatingsHandler();
        using var factory = portal.WithWebHostBuilder(web => web
            .UseSetting("Google:ClientId", "test-client")
            .UseSetting("Google:ClientSecret", Guid.NewGuid().ToString("N"))
            .UseSetting("Visits:Key", Guid.NewGuid().ToString("N"))
            .ConfigureServices(services => {
                services.Configure<GoogleOptions>(GoogleDefaults.AuthenticationScheme, options => options.BackchannelHttpHandler = new GoogleHandlerStub());
                services.AddHttpClient("visits").ConfigurePrimaryHttpMessageHandler(() => ratings);
            }));
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        var html = await client.GetStringAsync(Profile);
        html.ShouldContain("Entrar com o Google");
        html.ShouldNotContain("name=\"Skill\"");
        var fields = new Dictionary<string, string> {
            ["__RequestVerificationToken"] = Token(html), ["Group"] = "0", ["Skill"] = "5",
            ["Pressure"] = "2", ["FairPlay"] = "4", ["Vision"] = "1", ["Effort"] = "3"
        };
        Task<HttpResponseMessage> Vote() => client.PostAsync(Player + "/avaliar", new FormUrlEncodedContent(fields));
        (await Vote()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var challenge = await client.PostAsync(Player + "/entrar", new FormUrlEncodedContent(fields));
        challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var destination = challenge.Headers.Location!;
        destination.Host.ShouldBe("accounts.google.com");
        var query = QueryHelpers.ParseQuery(destination.Query);
        query["redirect_uri"].ToString().ShouldBe("https://localhost/signin-google");
        var callback = await client.GetAsync(QueryHelpers.AddQueryString("/signin-google?code=test", "state", query["state"].ToString()));
        callback.Headers.Location!.OriginalString.ShouldBe(Profile + "#avaliacoes");
        html = await client.GetStringAsync(Profile);
        Regex.Matches(RatingForm(html), "type=\"radio\"").Count.ShouldBe(36);
        fields["__RequestVerificationToken"] = Token(html);
        fields["Group"] = "6";
        (await Vote()).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        fields.Remove("Group");
        (await Vote()).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        fields["Group"] = "0";
        fields["voter"] = "outra-conta";
        (await Vote()).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        ratings.Voter.ShouldNotBeNull().ShouldMatch("^[A-F0-9]{64}$");
        ratings.Scores.ShouldBe(new PlayerScores(0, 5, 2, 3, 4, 1));
        html = await client.GetStringAsync(Profile);
        WebUtility.HtmlDecode(html).ShouldContain("Editar minha avaliação");
        Regex.Matches(RatingForm(html), "checked=\"checked\"").Count.ShouldBe(6);
        fields["Group"] = "4";
        (await Vote()).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        ratings.Scores!.Group.ShouldBe(4);
        (await client.PostAsync(Player + "/sair", new FormUrlEncodedContent(fields))).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        html = await client.GetStringAsync(Profile);
        html.ShouldNotContain("name=\"Skill\"");
        WebUtility.HtmlDecode(html).ShouldContain("1 avaliação");
    }

    private sealed class GoogleHandlerStub : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = request.Method == HttpMethod.Post
                ? JsonContent.Create(new { access_token = "simulated", token_type = "Bearer", expires_in = 3600 })
                : JsonContent.Create(new { id = "google-subject", sub = "google-subject" });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    private sealed class RatingsHandler : HttpMessageHandler
    {
        public string? Voter { get; private set; }
        public PlayerScores? Scores { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/internal/visits") return new(HttpStatusCode.NoContent);
            request.RequestUri.AbsolutePath.ShouldBe($"/internal/players/{FixtureApi.PlayerId:D}/ratings");
            request.Headers.Contains("X-Viw-Visits").ShouldBeTrue();
            var voter = request.Headers.TryGetValues("X-Viw-Voter", out var values) ? values.Single() : null;
            if (request.Method == HttpMethod.Put)
            {
                Voter = voter;
                Scores = await request.Content!.ReadFromJsonAsync<PlayerScores>(ct);
                return new(HttpStatusCode.NoContent);
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new RatingSummary(
                Scores is null ? 0 : 1, Scores?.Group ?? 0, 5, 2, 3, 4, 1, voter == Voter ? Scores : null)) };
        }
    }
}
