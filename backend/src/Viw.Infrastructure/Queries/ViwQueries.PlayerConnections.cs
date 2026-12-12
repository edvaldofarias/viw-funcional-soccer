using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Domain.Competition.Enum;

namespace Viw.Infrastructure.Queries;

public sealed partial class ViwQueries
{
    public async Task<PlayerConnectionsResponse?> PlayerConnectionsAsync(string slug, CancellationToken ct)
    {
        var playerId = await db.PlayerRecords.AsNoTracking().Where(x => x.Slug == slug)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (playerId is null) return null;

        var pairs = await (from own in db.PlayerMatchStatisticsRecords.AsNoTracking()
            join ownSource in LinkedSources(playerId.Value) on own.SourcePlayerId equals ownSource.Id
            join match in db.MatchRecords.AsNoTracking() on own.MatchId equals match.Id
            join other in db.PlayerMatchStatisticsRecords.AsNoTracking() on own.MatchId equals other.MatchId
            join source in db.SourcePlayerRecords.AsNoTracking() on other.SourcePlayerId equals source.Id
            join link in db.PlayerIdentityLinkRecords.AsNoTracking().Where(x => x.UnlinkedAt == null)
                on source.Id equals link.SourcePlayerId into links
            from link in links.DefaultIfEmpty()
            where match.Status == MatchStatus.Finished && own.Appearances == 1 && other.Appearances == 1 &&
                other.SourcePlayerId != own.SourcePlayerId && (link == null || link.PlayerId != playerId.Value) &&
                (own.TeamEntryId == match.HomeTeamId || own.TeamEntryId == match.AwayTeamId) &&
                (other.TeamEntryId == match.HomeTeamId || other.TeamEntryId == match.AwayTeamId)
            select new
            {
                match.Id, match.HomeTeamId, match.HomeScore, match.AwayScore,
                OwnTeamId = own.TeamEntryId, OtherTeamId = other.TeamEntryId,
                source.EditionId, SourceId = source.Id, source.OriginalName, source.SourceImageAssetId,
                PlayerId = link == null ? (Guid?)null : link.PlayerId
            }).ToArrayAsync(ct);

        if (pairs.Length == 0) return new([], [], [], []);

        var playerIds = pairs.Where(x => x.PlayerId != null).Select(x => x.PlayerId!.Value).Distinct().ToArray();
        var people = await ProjectPlayers(db.PlayerRecords.AsNoTracking().Where(x => playerIds.Contains(x.Id)))
            .ToDictionaryAsync(x => x.Id, ct);
        var editionIds = pairs.Where(x => x.PlayerId == null).Select(x => x.EditionId).Distinct().ToArray();
        var editions = (await db.ChampionshipEditionRecords.AsNoTracking().Where(x => editionIds.Contains(x.Id))
            .ToArrayAsync(ct)).ToDictionary(x => x.Id, EditionDto);

        var totals = pairs.GroupBy(x => (Id: x.PlayerId ?? x.SourceId, Linked: x.PlayerId != null)).Select(group =>
        {
            var first = group.First();
            var player = group.Key.Linked ? people[group.Key.Id] :
                new PlayerResponse(first.SourceId, "", first.OriginalName, first.SourceImageAssetId);
            var edition = group.Key.Linked ? null : editions[first.EditionId];
            var games = group.DistinctBy(x => x.Id).ToArray();
            var opponents = games.Where(x => x.OwnTeamId != x.OtherTeamId).ToArray();
            var wins = opponents.Count(x => x.HomeScore != null && x.AwayScore != null &&
                (x.OwnTeamId == x.HomeTeamId ? x.HomeScore > x.AwayScore : x.AwayScore > x.HomeScore));
            var losses = opponents.Count(x => x.HomeScore != null && x.AwayScore != null &&
                (x.OwnTeamId == x.HomeTeamId ? x.HomeScore < x.AwayScore : x.AwayScore < x.HomeScore));
            return new ConnectionTotals(player, edition, opponents.Length, wins, losses,
                games.Count(x => x.OwnTeamId == x.OtherTeamId));
        }).ToArray();

        PlayerConnectionResponse[] Rank(Func<ConnectionTotals, int> count) => totals
            .Where(x => count(x) > 0).OrderByDescending(count)
            .ThenBy(x => x.Player.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Player.Id)
            .Select(x => new PlayerConnectionResponse(x.Player, count(x), x.Edition)).ToArray();

        return new(Rank(x => x.Opponents), Rank(x => x.Wins), Rank(x => x.Losses), Rank(x => x.Teammates));
    }

    private sealed record ConnectionTotals(PlayerResponse Player, EditionResponse? Edition,
        int Opponents, int Wins, int Losses, int Teammates);
}
