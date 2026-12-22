using Viw.Contracts.Catalog;
using Viw.Domain.Competition;
using Viw.Domain.Competition.Enum;
using Viw.Infrastructure.Queries;
using Viw.IntegrationTests.Support;

namespace Viw.IntegrationTests.Api;

public sealed class PlayerResultsSqlTests
{
    [SqlServerFact]
    public async Task Streaks_follow_linked_players_across_editions_and_reset_on_unknown_participation()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var d = database.Data;
        var old = new SourcePlayer { EditionId = d.OtherEdition.Id, Provider = "fixture", ExternalId = "old", OriginalName = "Anterior" };
        var away = TeamEntry.Create(d.OtherEdition.Id, "fixture", "old-away", "Outro");
        db.AddRange(old, away, d.CreateIdentityLink(),
            new PlayerIdentityLink { EditionId = old.EditionId, SourcePlayerId = old.Id, PlayerId = d.Player.Id,
                LinkedAt = DateTimeOffset.UtcNow, LinkedBy = "test", Reason = "Conferido" });
        Match Game(int day, bool previous, int margin, int? presence = 1)
        {
            var game = new Match {
                EditionId = previous ? old.EditionId : d.Edition.Id, Provider = "fixture", ExternalId = $"game-{day}",
                ScheduledAt = DateTimeOffset.UnixEpoch.AddDays(day), Status = MatchStatus.Finished, Revision = 1,
                HomeTeamId = previous ? d.ForeignTeam.Id : d.Home.Id, AwayTeamId = previous ? away.Id : d.Away.Id,
                HomeScore = 1 + margin, AwayScore = 1
            };
            db.AddRange(game, new PlayerMatchStatistics {
                EditionId = game.EditionId, MatchId = game.Id, TeamEntryId = game.HomeTeamId.Value,
                SourcePlayerId = previous ? old.Id : d.SourcePlayer.Id, Appearances = presence, Revision = 1
            });
            return game;
        }
        Game(1, true, 0);
        var last = Game(2, true, -1);
        var first = Game(3, false, -1);
        Game(4, false, 0);
        Game(5, false, -1, 0);
        Game(6, false, 1);
        Game(7, false, 1, null);
        Game(8, false, 1);
        await db.SaveChangesAsync();
        var queries = new ViwQueries(db);
        async Task<PlayerResultsRankingResponse> Read(Guid? edition = null) =>
            (await queries.PlayerResultsAsync(new() { IncludeStreaks = true, EditionId = edition }, default)).Items.Single();
        var all = await Read();
        all.WinlessStreak.ShouldBe(4);
        all.UnbeatenStreak.ShouldBe(2);
        (await Read(d.Edition.Id)).WinlessStreak.ShouldBe(2);
        last.HomeScore = 1;
        first.HomeScore = 2;
        await db.SaveChangesAsync();
        (await Read()).UnbeatenStreak.ShouldBe(5);
        (await Read()).WinlessStreak.ShouldBe(0);
        (await Read(d.Edition.Id)).UnbeatenStreak.ShouldBe(3);
        first.ScheduledAt = DateTimeOffset.UnixEpoch.AddDays(2);
        await db.SaveChangesAsync();
        (await Read()).WinlessStreak.ShouldBeNull();
    }

    [SqlServerFact]
    public async Task Raio_X_limits_each_ranking_and_orders_scorers_by_goals_and_keepers_by_games()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var d = database.Data;
        SourcePlayer Source(string name, bool keeper) => new()
        {
            EditionId = d.Edition.Id, ExternalId = name, Provider = "fixture", OriginalName = name,
            AssignedPosition = keeper ? "Goleiro" : null
        };
        PlayerMatchStatistics Fact(SourcePlayer source, Match match, Guid teamId, int? presence, int goals = 0) =>
            new() { EditionId = match.EditionId, SourcePlayerId = source.Id, MatchId = match.Id,
                TeamEntryId = teamId, Appearances = presence, Goals = goals, IsComplete = true, Revision = 1 };
        var leader = Source("Goleiro frequente", true);
        var absent = Source("Goleiro sem presença", true);
        db.AddRange(leader, absent);
        for (var i = 1; i <= 12; i++)
        {
            var match = d.CreateMatch();
            match.ExternalId = $"jogo-{i}";
            match.Status = MatchStatus.Finished;
            match.HomeScore = i;
            match.AwayScore = i + 1;
            var scorer = Source($"Artilheiro {i}", false);
            var keeper = Source($"Goleiro {i}", true);
            db.AddRange(match, scorer, keeper, Fact(scorer, match, d.Home.Id, 1, i),
                Fact(leader, match, d.Home.Id, 1), Fact(keeper, match, d.Away.Id, 1));
            if (i == 1) db.Add(Fact(absent, match, d.Away.Id, null, 1));
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var rankings = await new ViwQueries(db).RaioXRankingAsync(default);

        rankings.Scorers.Select(x => x.Goals).ShouldBe(Enumerable.Range(3, 10).Reverse().Select(x => (long)x));
        rankings.Goalkeepers.Select(x => x.Statistics.Played).ShouldBe(new[] { 12L }.Concat(Enumerable.Repeat(1L, 9)));
        rankings.Goalkeepers[0].Player.Id.ShouldBe(leader.Id);
    }

    [SqlServerFact]
    public async Task Raio_X_profiles_keep_only_documented_duels_and_report_sequences_and_partial_data()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var d = database.Data;
        var archived = (await db.ChampionshipEditionRecords.FindAsync(d.Edition.Id)).ShouldNotBeNull();
        archived.Status = EditionStatus.Archived;
        var homeTeam = (await db.TeamEntryRecords.FindAsync(d.Home.Id)).ShouldNotBeNull();
        var awayTeam = (await db.TeamEntryRecords.FindAsync(d.Away.Id)).ShouldNotBeNull();
        homeTeam.UpdateFromSource(homeTeam.Name, null, null, 3);
        awayTeam.UpdateFromSource(awayTeam.Name, null, null, 0);
        SourcePlayer Source(string name, bool keeper, Guid? editionId = null) => new()
        {
            EditionId = editionId ?? d.Edition.Id, ExternalId = name, Provider = "fixture", OriginalName = name,
            AssignedPosition = keeper ? "Goleiro" : null
        };
        var keeper = Source("Titular", true);
        var backup = Source("Reserva", true);
        var teammate = Source("Parceiro", false);
        var rival = Source("Rival", false);
        var earlier = Source("Nome anterior", false, d.OtherEdition.Id);
        db.AddRange(keeper, backup, teammate, rival, earlier, d.CreateIdentityLink(),
            new PlayerIdentityLink { EditionId = earlier.EditionId, SourcePlayerId = earlier.Id, PlayerId = d.Player.Id,
                LinkedAt = DateTimeOffset.UtcNow, LinkedBy = "test", Reason = "Conferido" },
            new PlayerRegistration { EditionId = earlier.EditionId, SourcePlayerId = earlier.Id, TeamEntryId = d.ForeignTeam.Id,
                ValidFrom = DateTimeOffset.UtcNow });
        int day = 0;
        void Game(int home, int away, int goals, int rivalGoals = 0, int? backupPresence = 0,
            int? ownPresence = 1, bool complete = true)
        {
            var match = d.CreateMatch();
            match.ExternalId = $"partida-{++day}";
            match.ScheduledAt = new DateTimeOffset(2026, 8, day, 14, 0, 0, TimeSpan.Zero);
            match.Status = MatchStatus.Finished;
            match.HomeScore = home;
            match.AwayScore = away;
            match.HomePenalties = 4;
            match.AwayPenalties = 3;
            PlayerMatchStatistics Fact(SourcePlayer source, Guid teamId, int? presence, int scored = 0) =>
                new() { EditionId = match.EditionId, SourcePlayerId = source.Id, MatchId = match.Id,
                    TeamEntryId = teamId, Appearances = presence, Goals = scored, IsComplete = complete, Revision = 1,
                    YellowCards = source.Id == d.SourcePlayer.Id && day <= 2 ? 1 : 0 };
            db.AddRange(match, Fact(d.SourcePlayer, d.Home.Id, ownPresence, goals), Fact(keeper, d.Away.Id, 1),
                Fact(backup, d.Away.Id, backupPresence), Fact(teammate, d.Home.Id, 1), Fact(rival, d.Away.Id, 1, rivalGoals));
        }
        Game(3, 0, 3);
        Game(0, 0, 0);
        Game(1, 2, 1, rivalGoals: 2, backupPresence: null);
        Game(0, 1, 0, rivalGoals: 1, ownPresence: null);
        Game(0, 1, 0, rivalGoals: 1);
        Game(1, 1, 0, complete: false);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var queries = new ViwQueries(db);

        var scorer = (await queries.RaioXProfileAsync(d.Player.Id, false, default)).ShouldNotBeNull();
        (scorer.Goals, scorer.HatTricks, scorer.MostGoalsInAGame, scorer.UnbeatenStreak).ShouldBe((4L, 1, 3, 2));
        scorer.Results.ShouldBe(new PlayerResultsResponse(5, 1, 2, 2));
        scorer.Editions.Select(x => (x.Edition.Id, x.Played, x.Goals))
            .ShouldBe([(d.Edition.Id, 5, 4L), (d.OtherEdition.Id, 0, 0L)]);
        (scorer.Editions[0].FinalPosition, scorer.Editions[0].YellowCards).ShouldBe((2, 2L));
        scorer.Editions[1].FinalPosition.ShouldBeNull();
        (scorer.Teammates.Single().Player.Id, scorer.Teammates[0].Total).ShouldBe((teammate.Id, 5L));
        scorer.Opponents.ShouldContain(x => x.Player.Id == keeper.Id && x.Total == 5);
        (scorer.GoalkeepersFaced.Single().Player.Id, scorer.GoalkeepersFaced[0].Total).ShouldBe((keeper.Id, 3L));
        scorer.HasPartialSheets.ShouldBeTrue();

        var profile = (await queries.RaioXProfileAsync(keeper.Id, true, default)).ShouldNotBeNull();
        profile.Goalkeeping.ShouldBe(new RaioXGoalkeepingResponse(6, 6, 3, 5, 2, 0));
        (profile.ScorersFaced.Single().Player.Id, profile.ScorersFaced[0].Total).ShouldBe((d.Player.Id, 3L));
        (await queries.RaioXProfileAsync(d.SourcePlayer.Id, true, default)).ShouldBeNull();
    }

    [SqlServerFact]
    public async Task Dream_teams_split_each_role_without_repeats_and_score_official_results_once()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var d = database.Data;
        var edition = await db.ChampionshipEditionRecords.FindAsync(d.Edition.Id);
        edition!.Status = EditionStatus.Archived;
        var home = await db.TeamEntryRecords.FindAsync(d.Home.Id);
        var away = await db.TeamEntryRecords.FindAsync(d.Away.Id);
        home!.UpdateFromSource(home.Name, null, null, 0);
        away!.UpdateFromSource(away.Name, null, null, 3);
        var first = new CompetitionPhase { EditionId = edition.Id, ExternalId = "first", Name = "Grupos", SortOrder = 1 };
        var final = new CompetitionPhase { EditionId = edition.Id, ExternalId = "final", Name = "Final", SortOrder = 2 };
        var groupGame = d.CreateMatch();
        groupGame.PhaseId = first.Id;
        groupGame.Status = MatchStatus.Finished;
        groupGame.HomeScore = 2;
        groupGame.AwayScore = 0;
        var finalGame = d.CreateMatch();
        finalGame.ExternalId = "final";
        finalGame.PhaseId = final.Id;
        finalGame.Status = MatchStatus.Finished;
        finalGame.HomeScore = finalGame.AwayScore = 0;
        finalGame.HomePenalties = 4;
        finalGame.AwayPenalties = 3;
        PlayerMatchStatistics Fact(Guid id, Match match) => new() { EditionId = edition.Id,
            SourcePlayerId = id, TeamEntryId = home.Id, MatchId = match.Id, Appearances = 1, Revision = 1 };
        var scorer = Fact(d.SourcePlayer.Id, groupGame);
        scorer.Goals = 2;
        scorer.YellowCards = 1;
        scorer.RedCards = 1;
        db.AddRange(first, final, groupGame, finalGame, scorer, Fact(d.SourcePlayer.Id, finalGame),
            d.CreateIdentityLink(), d.CreateTopScorerAward(), new PlayerRegistration { EditionId = edition.Id,
                SourcePlayerId = d.SourcePlayer.Id, TeamEntryId = home.Id, ValidFrom = DateTimeOffset.UtcNow });
        for (var i = 0; i < 37; i++)
        {
            var source = new SourcePlayer { EditionId = edition.Id, ExternalId = $"s{i}", Provider = "fixture",
                OriginalName = $"Atleta {i:D2}", AssignedPosition = i < 7 ? "Goleiro" : null };
            db.AddRange(source, Fact(source.Id, groupGame));
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await new ViwQueries(db).DreamTeamAsync(default);
        result.Teams.Count.ShouldBe(3);
        foreach (var team in result.Teams)
        {
            team.Count(x => x.Goalkeeper).ShouldBe(2);
            team.Count(x => !x.Goalkeeper).ShouldBe(10);
        }
        result.Teams.SelectMany(t => t).Select(x => x.Player.Id).Distinct().Count().ShouldBe(36);
        var best = result.Teams[0].First(x => !x.Goalkeeper);
        best.Player.Id.ShouldBe(d.Player.Id);
        (best.Goals, best.FirstWins, best.KnockoutWins, best.Podium.Titles, best.Awards).ShouldBe((2L, 1, 1, 1, 1));
        best.Points.ShouldBe(34);
        result.Teams[2][0].Player.Name.ShouldBe("Atleta 04");
    }

    [SqlServerFact]
    public async Task Phase_rankings_count_confirmed_games_and_use_valid_penalties_only_to_break_ties()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var data = database.Data;
        CompetitionPhase Phase(string name, int order) =>
            new() { EditionId = data.Edition.Id, Name = name, ExternalId = name, SortOrder = order };
        var first = Phase("Grupos", 5);
        var semi = Phase("Semi", 10);
        var final = Phase("Final", 15);
        var visitor = new SourcePlayer { EditionId = data.Edition.Id, Provider = "fixture", ExternalId = "visitor", OriginalName = "Visitante" };
        db.AddRange(first, semi, final, visitor, data.CreateIdentityLink(),
            new CompetitionPhase { EditionId = data.OtherEdition.Id, Name = "Outra", ExternalId = "other", SortOrder = 1 });
        void Game(string id, CompetitionPhase? phase, int home, int away, int? homePens, int? awayPens,
            int? presence = 1, MatchStatus status = MatchStatus.Finished)
        {
            var game = data.CreateMatch();
            game.ExternalId = id; game.PhaseId = phase?.Id; game.Status = status;
            game.HomeScore = home; game.AwayScore = away;
            game.HomePenalties = homePens; game.AwayPenalties = awayPens;
            PlayerMatchStatistics Fact(Guid player, Guid team) => new()
            {
                EditionId = game.EditionId, MatchId = game.Id, SourcePlayerId = player, TeamEntryId = team,
                Appearances = presence, Goals = 1, Revision = 1
            };
            db.AddRange(game, Fact(data.SourcePlayer.Id, data.Home.Id), Fact(visitor.Id, data.Away.Id));
        }
        Game("groups", first, 1, 1, 4, 2);
        Game("absent", first, 1, 0, null, null, 0);
        Game("unknown", first, 2, 0, null, null, null);
        Game("live", first, 3, 0, null, null, status: MatchStatus.Live);
        Game("no-phase", null, 1, 0, null, null);
        Game("semi", semi, 0, 0, 0, 3);
        Game("partial", semi, 2, 2, null, 3);
        Game("invalid", semi, 2, 2, -1, 3);
        Game("final", final, 2, 1, 0, 4);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var queries = new ViwQueries(db);
        var groups = await queries.PlayerResultsAsync(new() { Phase = PlayerResultsPhase.First }, default);
        var knockout = await queries.PlayerResultsAsync(new() { Phase = PlayerResultsPhase.Knockout, EditionId = data.Edition.Id }, default);
        var overall = await queries.PlayerResultsAsync(new(), default);

        groups.Items.Select(x => x.Results).ShouldBe([new PlayerResultsResponse(1, 1, 0, 0), new PlayerResultsResponse(1, 0, 0, 1)]);
        groups.Items.Last().Player.Id.ShouldBe(visitor.Id);
        knockout.Items.Count.ShouldBe(2);
        knockout.Items.ShouldAllBe(x => x.Results == new PlayerResultsResponse(4, 1, 2, 1));
        overall.Items.Single(x => x.Player.Id == data.Player.Id).Results.ShouldBe(new PlayerResultsResponse(6, 2, 4, 0));
    }

    [SqlServerFact]
    public async Task Results_merge_linked_editions_keep_unlinked_registrations_apart_and_ignore_unconfirmed_games()
    {
        // Arrange
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context; var data = database.Data;
        var oldSource = new SourcePlayer { EditionId = data.OtherEdition.Id, Provider = "fixture", ExternalId = "old-player", OriginalName = "Nome anterior" };
        var loner = new SourcePlayer { EditionId = data.Edition.Id, Provider = "fixture", ExternalId = "loner", OriginalName = "Sem vínculo" };
        var scorer = new SourcePlayer { EditionId = data.Edition.Id, Provider = "fixture", ExternalId = "scorer", OriginalName = "Presença desconhecida" };
        var oldAway = TeamEntry.Create(data.OtherEdition.Id, "fixture", "old-away", "Outro");
        Match Game(string id, int? home, int? away, MatchStatus status = MatchStatus.Finished)
        {
            var match = data.CreateMatch();
            match.ExternalId = id; match.Status = status; match.HomeScore = home; match.AwayScore = away;
            return match;
        }
        var win = Game("win", 2, 0);
        var draw = Game("draw", 1, 1);
        var absent = Game("absent", 5, 0);
        var live = Game("live", 3, 0, MatchStatus.Live);
        var oldLoss = new Match { EditionId = data.OtherEdition.Id, Provider = "fixture", ExternalId = "old-loss",
            HomeTeamId = data.ForeignTeam.Id, AwayTeamId = oldAway.Id, Status = MatchStatus.Finished, HomeScore = 0, AwayScore = 3, Revision = 1 };
        PlayerMatchStatistics Fact(Match match, Guid source, Guid team, int? appearances = 1, int goals = 0) => new() {
            EditionId = match.EditionId, MatchId = match.Id, SourcePlayerId = source, TeamEntryId = team,
            Goals = goals, YellowCards = 0, RedCards = 0, Appearances = appearances, IsComplete = true, Revision = 1 };
        db.AddRange(oldSource, loner, scorer, oldAway, win, draw, absent, live, oldLoss, data.CreateIdentityLink(),
            new PlayerIdentityLink { EditionId = data.OtherEdition.Id, SourcePlayerId = oldSource.Id, PlayerId = data.Player.Id,
                LinkedAt = DateTimeOffset.UtcNow, LinkedBy = "test", Reason = "Conferido" },
            Fact(win, data.SourcePlayer.Id, data.Home.Id, goals: 3), Fact(draw, data.SourcePlayer.Id, data.Home.Id, goals: 1),
            Fact(absent, data.SourcePlayer.Id, data.Home.Id, 0),
            Fact(live, data.SourcePlayer.Id, data.Home.Id, goals: 3), Fact(oldLoss, oldSource.Id, data.ForeignTeam.Id, goals: 4),
            Fact(win, loner.Id, data.Away.Id), Fact(draw, loner.Id, data.Away.Id, null),
            Fact(draw, scorer.Id, data.Away.Id, null, 2), Fact(absent, scorer.Id, data.Away.Id, 0));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var queries = new ViwQueries(db);
        // Act
        var all = await queries.PlayerResultsAsync(new(), default);
        var secondPage = await queries.PlayerResultsAsync(new() { Page = 2, PageSize = 1 }, default);
        var previous = await queries.PlayerResultsAsync(new() { EditionId = data.OtherEdition.Id }, default);
        // Assert
        all.TotalCount.ShouldBe(3);
        var linked = all.Items[0];
        linked.Player.ShouldBe(new PlayerResponse(data.Player.Id, data.Player.Slug, data.Player.DisplayName, null));
        linked.Results.ShouldBe(new PlayerResultsResponse(3, 1, 1, 1));
        (linked.Goals, linked.HatTricks).ShouldBe((8, 2));
        linked.Editions.Select(x => x.Id).ShouldBe([data.Edition.Id, data.OtherEdition.Id]);
        var unlinked = all.Items[1];
        unlinked.Player.ShouldBe(new PlayerResponse(loner.Id, "", "Sem vínculo", null));
        unlinked.Results.ShouldBe(new PlayerResultsResponse(1, 0, 0, 1));
        (unlinked.Goals, unlinked.HatTricks).ShouldBe((0, 0));
        unlinked.Editions.Single().Id.ShouldBe(data.Edition.Id);
        var unconfirmed = all.Items[2];
        unconfirmed.Player.Id.ShouldBe(scorer.Id);
        unconfirmed.Results.ShouldBe(new PlayerResultsResponse(0, 0, 0, 0));
        (unconfirmed.Goals, unconfirmed.HatTricks).ShouldBe((2, 0));
        secondPage.TotalCount.ShouldBe(3);
        secondPage.Items.Single().Player.Id.ShouldBe(loner.Id);
        var filtered = previous.Items.Single();
        filtered.Player.Id.ShouldBe(data.Player.Id);
        filtered.Results.ShouldBe(new PlayerResultsResponse(1, 0, 0, 1));
        (filtered.Goals, filtered.HatTricks).ShouldBe((4, 1));
        filtered.Editions.Single().Id.ShouldBe(data.OtherEdition.Id);
        var teams = await queries.DreamTeamAsync(default);
        teams.Teams[0].Count.ShouldBe(3);
        teams.Teams[0].Single(x => x.Player.Id == data.Player.Id).Goals.ShouldBe(8);
        teams.Teams[1].ShouldBeEmpty();
        teams.Teams[2].ShouldBeEmpty();
        db.ChangeTracker.Entries().ShouldBeEmpty();
    }
}
