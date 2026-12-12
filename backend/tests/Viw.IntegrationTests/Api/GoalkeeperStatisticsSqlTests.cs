using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Domain.Competition;
using Viw.Domain.Competition.Enum;
using Viw.Infrastructure.Queries;
using Viw.IntegrationTests.Support;

namespace Viw.IntegrationTests.Api;

public sealed class GoalkeeperStatisticsSqlTests
{
    [SqlServerFact]
    public async Task Goalkeeper_totals_use_only_goalkeeper_editions_and_known_team_scores()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var data = database.Data;
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE [viw].[Match] NOCHECK CONSTRAINT [CK_Match_Finished]");

        SourcePlayer Source(Guid editionId, string id, string name) =>
            new() { EditionId = editionId, Provider = "fixture", ExternalId = id, OriginalName = name, AssignedPosition = "Goleiro" };
        PlayerIdentityLink Link(SourcePlayer source, Player player) => new() {
            EditionId = source.EditionId, SourcePlayerId = source.Id, PlayerId = player.Id,
            LinkedAt = DateTimeOffset.UtcNow, LinkedBy = "test", Reason = "Conferido"
        };
        var previousAway = TeamEntry.Create(data.OtherEdition.Id, "fixture", "away", "Visitante anterior");
        var invalidTeam = TeamEntry.Create(data.Edition.Id, "fixture", "invalid", "Equipe não participante");
        var oldTarget = Source(data.OtherEdition.Id, "target-old", "Jogador antigo");
        var currentKeeper = Source(data.Edition.Id, "keeper-current", "Nome atual");
        var oldKeeper = Source(data.OtherEdition.Id, "keeper-old", "Nome antigo");
        var currentUnlinked = Source(data.Edition.Id, "unlinked-current", "Sem vínculo");
        var oldUnlinked = Source(data.OtherEdition.Id, "unlinked-old", "Sem vínculo");
        var invalidKeeper = Source(data.Edition.Id, "invalid-keeper", "Equipe desconhecida");
        var noGames = Source(data.Edition.Id, "no-games", "Sem jogos");
        var noGamesPlayer = new Player { DisplayName = "Goleiro sem jogos", Slug = "sem-jogos" };
        Match OldGame(string id, Guid home, Guid away, int? homeScore, int? awayScore, MatchStatus status = MatchStatus.Finished) => new() {
            EditionId = data.OtherEdition.Id, Provider = "fixture", ExternalId = id, HomeTeamId = home, AwayTeamId = away,
            HomeScore = homeScore, AwayScore = awayScore, Status = status, Revision = 1
        };
        PlayerMatchStatistics Fact(Match game, SourcePlayer source, Guid team, int? present = 1, int goals = 0) => new() {
            EditionId = game.EditionId, MatchId = game.Id, SourcePlayerId = source.Id, TeamEntryId = team,
            Goals = goals, YellowCards = 0, RedCards = 0, Appearances = present, IsComplete = true, Revision = 1
        };

        var clean = OldGame("clean", data.ForeignTeam.Id, previousAway.Id, 2, 0);
        clean.HomePenalties = 0; clean.AwayPenalties = 5;
        var conceded = OldGame("conceded", previousAway.Id, data.ForeignTeam.Id, 3, 1);
        var unknownAttendance = OldGame("unknown-attendance", data.ForeignTeam.Id, previousAway.Id, 0, 0);
        var unknownScore = OldGame("unknown-score", data.ForeignTeam.Id, previousAway.Id, null, null);
        var absent = OldGame("absent", data.ForeignTeam.Id, previousAway.Id, 5, 0);
        var live = OldGame("live", data.ForeignTeam.Id, previousAway.Id, 10, 0, MatchStatus.Live);
        var current = data.CreateMatch();
        current.Status = MatchStatus.Finished; current.HomeScore = 10; current.AwayScore = 0;
        db.AddRange(previousAway, invalidTeam, oldTarget, currentKeeper, oldKeeper, currentUnlinked, oldUnlinked,
            invalidKeeper, noGames, noGamesPlayer, clean, conceded, unknownAttendance, unknownScore, absent, live, current,
            data.CreateIdentityLink(), Link(oldTarget, data.Player), Link(currentKeeper, data.OtherPlayer),
            Link(oldKeeper, data.OtherPlayer), Link(noGames, noGamesPlayer),
            new PlayerRegistration { EditionId = data.Edition.Id, SourcePlayerId = data.SourcePlayer.Id,
                TeamEntryId = data.Home.Id, ValidFrom = DateTimeOffset.UtcNow },
            new PlayerRegistration { EditionId = data.OtherEdition.Id, SourcePlayerId = oldTarget.Id,
                TeamEntryId = data.ForeignTeam.Id, ValidFrom = DateTimeOffset.UtcNow });
        db.AddRange(
            Fact(clean, oldTarget, data.ForeignTeam.Id, goals: 1), Fact(clean, oldUnlinked, previousAway.Id),
            Fact(conceded, oldTarget, data.ForeignTeam.Id), Fact(conceded, oldKeeper, previousAway.Id, goals: 1),
            Fact(unknownAttendance, oldTarget, data.ForeignTeam.Id, present: null, goals: 2),
            Fact(unknownScore, oldTarget, data.ForeignTeam.Id),
            Fact(absent, oldTarget, data.ForeignTeam.Id, present: 0),
            Fact(live, oldTarget, data.ForeignTeam.Id, goals: 10),
            Fact(current, data.SourcePlayer, data.Home.Id, goals: 5),
            Fact(current, currentKeeper, data.Away.Id, goals: 1),
            Fact(current, currentUnlinked, data.Away.Id),
            Fact(current, invalidKeeper, invalidTeam.Id));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var queries = new ViwQueries(db);
        var profile = (await queries.PlayerAsync(data.Player.Slug, default)).ShouldNotBeNull();
        profile.Statistics.Goals.ShouldBe(8);
        var goalkeeping = profile.Goalkeeping.ShouldNotBeNull();
        goalkeeping.Editions.Select(x => x.Id).ShouldBe([data.OtherEdition.Id]);
        (goalkeeping.Played, goalkeeping.ScoredGames, goalkeeping.CleanSheets, goalkeeping.GoalsAgainst, goalkeeping.Goals)
            .ShouldBe((3L, 2L, 1L, 3L, 3L));
        var firstHistory = (await queries.PlayerHistoryAsync(data.Player.Slug, new PageRequest { PageSize = 1 }, default)).ShouldNotBeNull();
        firstHistory.Items.Single().Position.ShouldBe("Jogador de linha");
        var secondHistory = (await queries.PlayerHistoryAsync(data.Player.Slug, new PageRequest { Page = 2, PageSize = 1 }, default)).ShouldNotBeNull();
        secondHistory.Items.Single().Position.ShouldBe("Goleiro");

        var noGamesProfile = (await queries.PlayerAsync(noGamesPlayer.Slug, default)).ShouldNotBeNull();
        var noGamesTotals = noGamesProfile.Goalkeeping.ShouldNotBeNull();
        noGamesTotals.Editions.Single().Id.ShouldBe(data.Edition.Id);
        (noGamesTotals.Played, noGamesTotals.ScoredGames, noGamesTotals.Goals).ShouldBe((0L, 0L, 0L));

        var all = await queries.GoalkeepersAsync(new PlayerResultsRequest(), default);
        all.TotalCount.ShouldBe(5);
        var target = all.Items.Single(x => x.Player.Id == data.Player.Id);
        (target.Statistics.Played, target.Statistics.ScoredGames, target.Statistics.CleanSheets,
            target.Statistics.GoalsAgainst, target.Statistics.Goals).ShouldBe((3L, 2L, 1L, 3L, 3L));
        var linked = all.Items.Single(x => x.Player.Id == data.OtherPlayer.Id);
        linked.Player.Slug.ShouldBe(data.OtherPlayer.Slug);
        linked.Statistics.Editions.Select(x => x.Id).ShouldBe([data.Edition.Id, data.OtherEdition.Id]);
        (linked.Statistics.Played, linked.Statistics.ScoredGames, linked.Statistics.GoalsAgainst, linked.Statistics.Goals)
            .ShouldBe((2L, 2L, 11L, 2L));
        var unlinked = all.Items.Where(x => x.Player.Name == "Sem vínculo").ToArray();
        unlinked.Length.ShouldBe(2);
        unlinked.All(x => x.Player.Slug == "").ShouldBeTrue();
        unlinked.Select(x => x.Statistics.Editions.Single().Id).ToHashSet()
            .SetEquals([data.Edition.Id, data.OtherEdition.Id]).ShouldBeTrue();
        var invalid = all.Items.Single(x => x.Player.Id == invalidKeeper.Id).Statistics;
        (invalid.Played, invalid.ScoredGames, invalid.CleanSheets, invalid.GoalsAgainst).ShouldBe((1L, 0L, 0L, 0L));

        var currentOnly = await queries.GoalkeepersAsync(new PlayerResultsRequest { EditionId = data.Edition.Id }, default);
        currentOnly.Items.ShouldNotContain(x => x.Player.Id == data.Player.Id);
        var currentLinked = currentOnly.Items.Single(x => x.Player.Id == data.OtherPlayer.Id).Statistics;
        (currentLinked.Played, currentLinked.GoalsAgainst, currentLinked.Goals).ShouldBe((1L, 10L, 1L));
        var page = await queries.GoalkeepersAsync(new PlayerResultsRequest { Page = 2, PageSize = 1 }, default);
        page.TotalCount.ShouldBe(5);
        page.Items.Single().Player.Id.ShouldBe(data.OtherPlayer.Id);
        db.ChangeTracker.Entries().ShouldBeEmpty();
    }
}
