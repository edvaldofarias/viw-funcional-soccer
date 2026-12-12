using Microsoft.EntityFrameworkCore;
using Viw.Domain.Competition;
using Viw.Domain.Competition.Enum;
using Viw.Infrastructure.Queries;
using Viw.IntegrationTests.Support;

namespace Viw.IntegrationTests.Api;

public sealed class PlayerConnectionsSqlTests
{
    [SqlServerFact]
    public async Task Connections_count_confirmed_pairs_by_match_and_unify_only_active_identities()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var data = database.Data;
        var queries = new ViwQueries(db);
        (await queries.PlayerConnectionsAsync("inexistente", default)).ShouldBeNull();
        var empty = (await queries.PlayerConnectionsAsync(data.Player.Slug, default)).ShouldNotBeNull();
        empty.Opponents.ShouldBeEmpty();
        empty.Wins.ShouldBeEmpty();
        empty.Losses.ShouldBeEmpty();
        empty.Teammates.ShouldBeEmpty();

        // Simula um placar histórico ausente, ainda que o esquema atual normalmente exija placar em jogos encerrados.
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE [viw].[Match] NOCHECK CONSTRAINT [CK_Match_Finished]");
        SourcePlayer Source(Guid editionId, string id, string name) =>
            new() { EditionId = editionId, Provider = "fixture", ExternalId = id, OriginalName = name };
        PlayerIdentityLink Link(SourcePlayer source, Player player) => new() {
            EditionId = source.EditionId, SourcePlayerId = source.Id, PlayerId = player.Id,
            LinkedAt = DateTimeOffset.UtcNow.AddDays(-1), LinkedBy = "test", Reason = "Conferido"
        };
        Match Game(string id, int? home, int? away, MatchStatus status = MatchStatus.Finished)
        {
            var game = data.CreateMatch();
            game.ExternalId = id; game.Status = status; game.HomeScore = home; game.AwayScore = away;
            return game;
        }
        PlayerMatchStatistics Fact(Match game, SourcePlayer source, Guid team, int? present = 1, bool complete = true) => new() {
            EditionId = game.EditionId, MatchId = game.Id, SourcePlayerId = source.Id, TeamEntryId = team,
            Goals = 0, YellowCards = 0, RedCards = 0, Appearances = present, IsComplete = complete, Revision = 1
        };

        var oldTarget = Source(data.OtherEdition.Id, "old-target", "Nome antigo");
        var opponent = Source(data.Edition.Id, "opponent", "Nome da edição");
        var oldOpponent = Source(data.OtherEdition.Id, "old-opponent", "Outro nome antigo");
        var unlinked = Source(data.Edition.Id, "unlinked", "Cadastro repetido");
        var oldUnlinked = Source(data.OtherEdition.Id, "old-unlinked", "Cadastro repetido");
        var teammate = Source(data.Edition.Id, "teammate", "Companheiro");
        var formerLink = Source(data.Edition.Id, "former-link", "Vínculo encerrado");
        var unknown = Source(data.Edition.Id, "unknown", "Participação desconhecida");
        var absent = Source(data.Edition.Id, "absent", "Ausente");
        var invalid = Source(data.Edition.Id, "invalid", "Equipe inválida");
        var thirdTeam = TeamEntry.Create(data.Edition.Id, "fixture", "third", "Terceira equipe");
        var oldOtherTeam = TeamEntry.Create(data.OtherEdition.Id, "fixture", "old-away", "Outro time");
        var former = Link(formerLink, data.OtherPlayer);
        former.UnlinkedAt = DateTimeOffset.UtcNow; former.UnlinkedBy = "test";

        var win = Game("win", 2, 0);
        var loss = Game("loss", 0, 3);
        var draw = Game("draw", 1, 1);
        draw.HomePenalties = 0; draw.AwayPenalties = 5;
        var together = Game("together", 2, 1);
        var unknownScore = Game("unknown-score", null, null);
        var unknownTarget = Game("unknown-target", 2, 0);
        var unknownOthers = Game("unknown-others", 0, 1);
        var live = Game("live", 3, 0, MatchStatus.Live);
        var oldLoss = new Match {
            EditionId = data.OtherEdition.Id, Provider = "fixture", ExternalId = "old-loss",
            HomeTeamId = oldOtherTeam.Id, AwayTeamId = data.ForeignTeam.Id,
            HomeScore = 2, AwayScore = 0, Status = MatchStatus.Finished, Revision = 1
        };
        db.AddRange(oldTarget, opponent, oldOpponent, unlinked, oldUnlinked, teammate, formerLink,
            unknown, absent, invalid, thirdTeam, oldOtherTeam, win, loss, draw, together, unknownScore,
            unknownTarget, unknownOthers, live, oldLoss, data.CreateIdentityLink(), Link(oldTarget, data.Player),
            Link(opponent, data.OtherPlayer), Link(oldOpponent, data.OtherPlayer), former);
        db.AddRange(
            Fact(win, data.SourcePlayer, data.Home.Id), Fact(win, opponent, data.Away.Id, complete: false),
            Fact(win, unlinked, data.Away.Id), Fact(win, teammate, data.Home.Id), Fact(win, formerLink, data.Away.Id),
            Fact(loss, data.SourcePlayer, data.Home.Id), Fact(loss, opponent, data.Away.Id),
            Fact(loss, unlinked, data.Away.Id), Fact(loss, teammate, data.Home.Id),
            Fact(draw, data.SourcePlayer, data.Away.Id), Fact(draw, opponent, data.Home.Id),
            Fact(draw, unlinked, data.Home.Id), Fact(draw, teammate, data.Away.Id),
            Fact(together, data.SourcePlayer, data.Home.Id), Fact(together, opponent, data.Home.Id),
            Fact(together, teammate, data.Home.Id),
            Fact(unknownScore, data.SourcePlayer, data.Home.Id), Fact(unknownScore, opponent, data.Away.Id),
            Fact(unknownScore, teammate, data.Home.Id),
            Fact(unknownTarget, data.SourcePlayer, data.Home.Id, null), Fact(unknownTarget, opponent, data.Away.Id),
            Fact(unknownOthers, data.SourcePlayer, data.Home.Id), Fact(unknownOthers, unknown, data.Away.Id, null),
            Fact(unknownOthers, absent, data.Away.Id, 0), Fact(unknownOthers, invalid, thirdTeam.Id),
            Fact(live, data.SourcePlayer, data.Home.Id), Fact(live, opponent, data.Away.Id),
            Fact(oldLoss, oldTarget, data.ForeignTeam.Id), Fact(oldLoss, oldOpponent, oldOtherTeam.Id),
            Fact(oldLoss, oldUnlinked, oldOtherTeam.Id));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = (await queries.PlayerConnectionsAsync(data.Player.Slug, default)).ShouldNotBeNull();
        result.Opponents.Select(x => x.Matches).ShouldBe([5, 3, 1, 1]);
        var linkedOpponent = result.Opponents.Single(x => x.Player.Id == data.OtherPlayer.Id);
        linkedOpponent.Player.Name.ShouldBe(data.OtherPlayer.DisplayName);
        linkedOpponent.Player.Slug.ShouldBe(data.OtherPlayer.Slug);
        linkedOpponent.Edition.ShouldBeNull();
        result.Wins.Single(x => x.Player.Id == data.OtherPlayer.Id).Matches.ShouldBe(1);
        result.Losses.Single(x => x.Player.Id == data.OtherPlayer.Id).Matches.ShouldBe(2);
        result.Teammates.Single(x => x.Player.Id == data.OtherPlayer.Id).Matches.ShouldBe(1);
        result.Teammates.Single(x => x.Player.Id == teammate.Id).Matches.ShouldBe(5);

        var repeated = result.Opponents.Where(x => x.Player.Name == "Cadastro repetido").ToArray();
        repeated.Length.ShouldBe(2);
        repeated.Single(x => x.Player.Id == unlinked.Id).Matches.ShouldBe(3);
        repeated.Single(x => x.Player.Id == oldUnlinked.Id).Matches.ShouldBe(1);
        repeated.Select(x => x.Edition!.Id).ToHashSet().SetEquals([data.Edition.Id, data.OtherEdition.Id]).ShouldBeTrue();
        repeated.All(x => x.Player.Slug == "").ShouldBeTrue();
        result.Opponents.Single(x => x.Player.Id == formerLink.Id).Edition!.Id.ShouldBe(data.Edition.Id);
        result.Wins.Select(x => x.Player.Name).ShouldBe(["Cadastro repetido", "Pessoa B", "Vínculo encerrado"]);
        result.Opponents.ShouldNotContain(x => x.Player.Id == data.Player.Id || x.Player.Id == unknown.Id ||
            x.Player.Id == absent.Id || x.Player.Id == invalid.Id);
        db.ChangeTracker.Entries().ShouldBeEmpty();
    }
}
