using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Domain.Competition;
using Viw.Infrastructure.Admin;
using Viw.Infrastructure.Persistence;
using Viw.IntegrationTests.Support;

namespace Viw.IntegrationTests.Api;

public sealed class PlayerRatingsSqlTests
{
    private const string PortalKey = "test-only-key-for-the-portal-server";
    private static readonly string First = new('A', 64);
    private static readonly string Second = new('B', 64);
    private static readonly PlayerScores Zeros = new(0, 0, 0, 0, 0, 0);

    private static WebApplicationFactory<Program> Factory(SqlServerTestDatabase database) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web => web
            .UseSetting("ConnectionStrings:ViwDatabase", "")
            .UseSetting("Visits:Key", PortalKey)
            .ConfigureServices(s => s.AddViwPersistence(database.Context.Database.GetConnectionString()!)));

    [SqlServerFact]
    public async Task Requires_portal_key_valid_voter_and_complete_scores_for_existing_players()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        using var factory = Factory(database);
        using var client = factory.CreateClient();
        var path = $"/internal/players/{database.Data.Player.Id}/ratings";
        (await client.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PutAsJsonAsync(path, Zeros)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Add("X-Viw-Visits", PortalKey);
        (await client.PutAsJsonAsync(path, Zeros)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        foreach (var invalid in new[] { First[..63], First + "A", First.ToLowerInvariant(), new string('G', 64) })
        {
            client.DefaultRequestHeaders.Add("X-Viw-Voter", invalid);
            (await client.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await client.PutAsJsonAsync(path, Zeros)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            client.DefaultRequestHeaders.Remove("X-Viw-Voter");
        }
        client.DefaultRequestHeaders.Add("X-Viw-Voter", First);
        (await client.PutAsJsonAsync(path, Zeros with { Group = -1 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PutAsJsonAsync(path, Zeros with { Vision = 6 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PutAsJsonAsync(path, new { Group = 0 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var missing = $"/internal/players/{Guid.NewGuid()}/ratings";
        (await client.GetAsync(missing)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PutAsJsonAsync(missing, Zeros)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await database.Context.PlayerRatingRecords.AnyAsync()).ShouldBeFalse();
    }

    [SqlServerFact]
    public async Task Concurrent_votes_edit_one_rating_per_account_and_include_zero_in_averages()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        using var factory = Factory(database);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Viw-Visits", PortalKey);
        var id = database.Data.Player.Id;
        var path = $"/internal/players/{id}/ratings";
        var other = $"/internal/players/{database.Data.OtherPlayer.Id}/ratings";
        var empty = new RatingSummary(0, 0, 0, 0, 0, 0, 0, null);
        (await client.GetFromJsonAsync<RatingSummary>(path)).ShouldBe(empty);
        client.DefaultRequestHeaders.Add("X-Viw-Voter", First);
        var requests = Enumerable.Range(0, 4).Select(_ => client.PutAsJsonAsync(path, Zeros));
        (await Task.WhenAll(requests)).ShouldAllBe(r => r.StatusCode == HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<RatingSummary>(path)).ShouldBe(empty with { Count = 1, Mine = Zeros });
        var edited = new PlayerScores(5, 4, 3, 2, 1, 0);
        (await client.PutAsJsonAsync(path, edited)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<RatingSummary>(other)).ShouldBe(empty);
        (await client.PutAsJsonAsync(other, edited)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        client.DefaultRequestHeaders.Remove("X-Viw-Voter");
        client.DefaultRequestHeaders.Add("X-Viw-Voter", Second);
        (await client.GetFromJsonAsync<RatingSummary>(path))!.Mine.ShouldBeNull();
        var second = Zeros with { Vision = 3 };
        (await client.PutAsJsonAsync(path, second)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var expected = new RatingSummary(2, 2.5, 2, 1.5, 1, 0.5, 1.5, null);
        (await client.GetFromJsonAsync<RatingSummary>(path)).ShouldBe(expected with { Mine = second });
        client.DefaultRequestHeaders.Remove("X-Viw-Voter");
        (await client.GetFromJsonAsync<RatingSummary>(path)).ShouldBe(expected);
        client.DefaultRequestHeaders.Add("X-Viw-Voter", First);
        (await client.GetFromJsonAsync<RatingSummary>(path)).ShouldBe(expected with { Mine = edited });

        var admin = new AdminService(database.Context);
        var identity = await admin.IdentityAsync(id, default);
        await admin.DeleteIdentityAsync(id, identity.Player.Version, "editor", default);
        (await client.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await database.Context.PlayerRatingRecords.SingleAsync()).PlayerId.ShouldBe(database.Data.OtherPlayer.Id);
    }

    [SqlServerFact]
    public async Task Database_rejects_invalid_scores_without_api_validation()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        database.Context.Add(new PlayerRating { PlayerId = database.Data.Player.Id, Voter = First, Pressure = 6 });
        var error = await Should.ThrowAsync<DbUpdateException>(() => database.Context.SaveChangesAsync());
        error.InnerException!.Message.ShouldContain("CK_PlayerRating_Scores");
    }
}
