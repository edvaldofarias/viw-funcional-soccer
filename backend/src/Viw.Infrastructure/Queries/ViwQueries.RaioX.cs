using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Domain.Competition;
using Viw.Domain.Competition.Enum;
using Viw.Infrastructure.Statistics;

namespace Viw.Infrastructure.Queries;

public sealed partial class ViwQueries
{
    public async Task<RaioXRankingResponse> RaioXRankingAsync(CancellationToken ct)
    {
        var scorers = await PlayerResultsAsync(new() { PageSize = 10 }, rankByGoals: true, ct);
        var keepers = await GoalkeepersAsync(new() { PageSize = 10 }, ct);
        return new(scorers.Items, keepers.Items.Where(x => x.Statistics.Played > 0).ToArray());
    }

    public async Task<RaioXProfileResponse?> RaioXProfileAsync(Guid id, bool sourceRegistration, CancellationToken ct)
    {
        var links = db.PlayerIdentityLinkRecords.AsNoTracking().Where(x => x.UnlinkedAt == null);
        var sources = sourceRegistration
            ? db.SourcePlayerRecords.Where(x => x.Id == id && !links.Any(link => link.SourcePlayerId == x.Id))
            : LinkedSources(id);
        var player = sourceRegistration
            ? await sources.Select(x => new PlayerResponse(x.Id, "", x.OriginalName, x.SourceImageAssetId)).SingleOrDefaultAsync(ct)
            : await PlayerByIdAsync(id, ct);
        if (player is null) return null;

        var facts = db.PlayerMatchStatisticsRecords.AsNoTracking();
        var own = from fact in facts
                  join source in sources on fact.SourcePlayerId equals source.Id
                  join match in db.MatchRecords.AsNoTracking() on fact.MatchId equals match.Id
                  where match.Status == MatchStatus.Finished
                  select new { Fact = fact, Match = match, Goalkeeper = source.AssignedPosition == "Goleiro" };
        var ownRows = await own.ToArrayAsync(ct);
        if (!ownRows.Any(x => x.Fact.Appearances == 1 || x.Fact.Goals > 0)) return null;

        var games = ownRows.GroupBy(x => x.Match.Id).Select(group =>
        {
            var first = group.First();
            if (group.Count() != 1)
                throw new InvalidDataException("Mais de um cadastro da mesma identidade na súmula.");
            return new RaioXGame(first.Match, first.Fact, first.Goalkeeper);
        }).ToArray();

        var registrations = await (from registration in db.PlayerRegistrationRecords.AsNoTracking()
                                   join source in sources on registration.SourcePlayerId equals source.Id
                                   select new { registration.EditionId, registration.TeamEntryId }).Distinct().ToArrayAsync(ct);
        var playedEditions = games.Select(x => x.Match.EditionId).Distinct().ToArray();
        var editionIds = playedEditions.Concat(registrations.Select(x => x.EditionId)).Distinct().ToArray();
        var editions = (await db.ChampionshipEditionRecords.AsNoTracking()
                .Where(x => editionIds.Contains(x.Id)).ToArrayAsync(ct))
            .Select(EditionDto).OrderByDescending(x => x.Year).ThenByDescending(x => x.Semester)
            .ThenBy(x => x.Name).ThenBy(x => x.Id).ToArray();
        var editionsById = editions.ToDictionary(x => x.Id);
        var gamesByEdition = games.ToLookup(x => x.Match.EditionId);
        var discipline = (await new PlayerDisciplineReader(db).ReadAsync(sources, ct)).ToLookup(x => x.EditionId);
        var placements = await FinalPlacementsAsync(editions, ct);
        var bestPositions = registrations
            .Select(x => (x.EditionId, TeamId: x.TeamEntryId))
            .Concat(games.Where(x => x.HasBothTeams && (x.Present || x.Goals > 0))
                .Select(x => (x.Match.EditionId, TeamId: x.Fact.TeamEntryId)))
            .Distinct().Where(placements.ContainsKey).Select(x => placements[x])
            .Where(x => x.Position > 0).GroupBy(x => x.Edition.Id)
            .ToDictionary(x => x.Key, x => (int?)x.Min(p => p.Position));
        var career = editions.Select(edition => new RaioXEditionResponse(edition,
            gamesByEdition[edition.Id].Count(x => x.Present), gamesByEdition[edition.Id].Sum(x => (long)x.Goals),
            discipline[edition.Id].Sum(x => x.YellowCards), discipline[edition.Id].Sum(x => x.RedCards),
            bestPositions.GetValueOrDefault(edition.Id))).ToArray();

        var peerRows = await (from fact in facts
                              join source in db.SourcePlayerRecords.AsNoTracking() on fact.SourcePlayerId equals source.Id
                              join link in links on source.Id equals link.SourcePlayerId into activeLinks
                              from link in activeLinks.DefaultIfEmpty()
                              join identity in db.PlayerRecords.AsNoTracking() on link.PlayerId equals identity.Id into identities
                              from identity in identities.DefaultIfEmpty()
                              where own.Any(row => row.Match.Id == fact.MatchId && (row.Fact.Appearances == 1 || row.Fact.Goals > 0)) &&
                                  !sources.Any(x => x.Id == fact.SourcePlayerId) &&
                                  (fact.Appearances == 1 || fact.Goals > 0 ||
                                   (source.AssignedPosition == "Goleiro" && fact.Appearances == null))
                              select new
                              {
                                  fact.MatchId, fact.TeamEntryId, fact.Appearances, fact.Goals, fact.EditionId,
                                  Goalkeeper = source.AssignedPosition == "Goleiro", SourceId = source.Id,
                                  source.OriginalName, source.SourceImageAssetId,
                                  IdentityId = identity != null ? (Guid?)identity.Id : null,
                                  Slug = identity != null ? identity.Slug : null,
                                  Name = identity != null ? identity.DisplayName : null,
                                  ImageId = identity != null ? identity.OfficialImageId : null
                              }).ToArrayAsync(ct);
        var peers = peerRows.ToLookup(x => x.MatchId);
        var teammates = new List<RaioXPeerResponse>();
        var opponents = new List<RaioXPeerResponse>();
        var keepers = new List<RaioXPeerResponse>();
        var scorers = new List<RaioXPeerResponse>();
        foreach (var game in games.Where(x => x.HasBothTeams))
        {
            var participants = peers[game.Match.Id].Where(x => x.TeamEntryId == game.Fact.TeamEntryId || x.TeamEntryId == game.OpponentId).ToArray();
            // Sem minutos ou trocas, só destacamos confrontos em que não há outro goleiro possível na súmula.
            var possibleKeepers = participants.Where(x => x.Goalkeeper && x.Appearances != 0).ToLookup(x => x.TeamEntryId);
            var ownOnlyKeeper = game.Goalkeeper && game.Present && !possibleKeepers[game.Fact.TeamEntryId].Any();
            foreach (var peer in participants)
            {
                var identity = peer.IdentityId is { } playerId
                    ? new PlayerResponse(playerId, peer.Slug!, peer.Name!, peer.ImageId)
                    : new PlayerResponse(peer.SourceId, "", peer.OriginalName, peer.SourceImageAssetId);
                var sameTeam = peer.TeamEntryId == game.Fact.TeamEntryId;
                var edition = peer.IdentityId is null ? editionsById[peer.EditionId] : null;
                if (game.Present && peer.Appearances == 1)
                    (sameTeam ? teammates : opponents).Add(new(identity, edition, 1));
                if (sameTeam) continue;

                if (game.Goals > 0 && peer.Goalkeeper && peer.Appearances == 1 && possibleKeepers[peer.TeamEntryId].Count() == 1)
                    keepers.Add(new(identity, edition, game.Goals));
                if (ownOnlyKeeper && peer.Goals is > 0)
                    scorers.Add(new(identity, edition, peer.Goals.Value));
            }
        }

        var margins = games.Where(x => x.Present).Select(x => x.Margin).ToArray();
        var results = new PlayerResultsResponse(margins.LongLength, margins.Count(x => x > 0),
            margins.Count(x => x == 0), margins.Count(x => x < 0));
        var inGoal = games.Where(x => x.Goalkeeper).ToArray();
        var scoredGames = inGoal.Where(x => x.Present && x.GoalsAgainst != null).ToArray();
        var goalkeeping = inGoal.Any(x => x.Present) ? new RaioXGoalkeepingResponse(
            inGoal.LongCount(x => x.Present), scoredGames.Length, scoredGames.Count(x => x.GoalsAgainst == 0),
            scoredGames.Sum(x => (long)x.GoalsAgainst!.Value),
            LongestStreak(inGoal.Where(x => x.Fact.Appearances != 0)
                .Select(x => (x.Match.ScheduledAt, x.Present ? x.GoalsAgainst : null)), x => x == 0), inGoal.Sum(x => (long)x.Goals)) : null;
        return new(player, results, games.Sum(x => (long)x.Goals), games.Count(x => x.Goals >= 3), games.Max(x => x.Goals),
            LongestUnbeaten(games.Where(x => x.Fact.Appearances != 0)
                .Select(x => (x.Match.ScheduledAt, x.Present ? x.Margin : null))), goalkeeping, career,
            RankRaioXPeers(teammates), RankRaioXPeers(opponents), RankRaioXPeers(keepers), RankRaioXPeers(scorers),
            games.Any(x => !x.Fact.IsComplete || x.Fact.Revision != x.Match.Revision));
    }

    private static RaioXPeerResponse[] RankRaioXPeers(IEnumerable<RaioXPeerResponse> peers) =>
        peers.GroupBy(x => (x.Player.Id, x.Edition?.Id))
            .Select(group => group.First() with { Total = group.Sum(x => x.Total) })
            .OrderByDescending(x => x.Total).ThenBy(x => x.Player.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Player.Id).Take(5).ToArray();

    private static int? LongestUnbeaten(IEnumerable<(DateTimeOffset? Date, int? Value)> games) =>
        LongestStreak(games, x => x >= 0, x => x > 0);

    private static int? LongestStreak(IEnumerable<(DateTimeOffset? Date, int? Value)> games, Func<int, bool> qualifies,
        Func<int, bool>? hasDecisiveResult = null)
    {
        int current = 0, longest = 0;
        var decisive = false;
        DateTimeOffset? previous = null;
        foreach (var game in games.OrderBy(x => x.Date))
        {
            if (game.Date == null || game.Date == previous) return null;
            previous = game.Date;
            if (game.Value is not int value || !qualifies(value))
            {
                current = 0;
                decisive = false;
                continue;
            }
            current++;
            decisive |= hasDecisiveResult is null || hasDecisiveResult(value);
            if (decisive) longest = Math.Max(longest, current);
        }
        return longest;
    }

    private sealed record RaioXGame(Match Match, PlayerMatchStatistics Fact, bool Goalkeeper)
    {
        public bool Present => Fact.Appearances == 1;
        public int Goals => Fact.Goals ?? 0;
        private bool Home => Fact.TeamEntryId == Match.HomeTeamId;
        public Guid? OpponentId => Home ? Match.AwayTeamId : Match.HomeTeamId;
        public bool HasBothTeams => Match.HomeTeamId != null && Match.AwayTeamId != null &&
            Match.HomeTeamId != Match.AwayTeamId && (Home || Fact.TeamEntryId == Match.AwayTeamId);
        public int? GoalsAgainst => HasBothTeams && Match.HomeScore != null && Match.AwayScore != null
            ? Home ? Match.AwayScore : Match.HomeScore : null;
        public int? Margin => (Home ? Match.HomeScore : Match.AwayScore) - GoalsAgainst;
    }
}
