using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Domain.Competition.Enum;

namespace Viw.Infrastructure.Queries;

public sealed partial class ViwQueries
{
    private IQueryable<GoalkeeperFact> GoalkeeperFacts(Guid? editionId, Guid? playerId) =>
        from fact in db.PlayerMatchStatisticsRecords.AsNoTracking()
        join source in db.SourcePlayerRecords.AsNoTracking() on fact.SourcePlayerId equals source.Id
        join match in db.MatchRecords.AsNoTracking() on fact.MatchId equals match.Id
        join link in db.PlayerIdentityLinkRecords.AsNoTracking().Where(x => x.UnlinkedAt == null)
            on source.Id equals link.SourcePlayerId into links
        from link in links.DefaultIfEmpty()
        where source.AssignedPosition == "Goleiro" && match.Status == MatchStatus.Finished &&
            (editionId == null || fact.EditionId == editionId) &&
            (playerId == null || (link != null && link.PlayerId == playerId))
        select new GoalkeeperFact {
            PersonId = link != null ? link.PlayerId : source.Id, Linked = link != null,
            EditionId = fact.EditionId, Present = fact.Appearances == 1, Goals = fact.Goals ?? 0,
            GoalsAgainst = match.HomeScore == null || match.AwayScore == null ? null :
                fact.TeamEntryId == match.HomeTeamId ? match.AwayScore :
                fact.TeamEntryId == match.AwayTeamId ? match.HomeScore : (int?)null
        };

    private static IQueryable<GoalkeeperAggregate> GoalkeeperTotals(IQueryable<GoalkeeperFact> facts) =>
        facts.GroupBy(x => new { x.PersonId, x.Linked }).Select(group => new GoalkeeperAggregate {
            PersonId = group.Key.PersonId, Linked = group.Key.Linked,
            Played = group.LongCount(x => x.Present),
            ScoredGames = group.LongCount(x => x.Present && x.GoalsAgainst != null),
            CleanSheets = group.LongCount(x => x.Present && x.GoalsAgainst == 0),
            GoalsAgainst = group.Sum(x => x.Present ? (long)(x.GoalsAgainst ?? 0) : 0L),
            Goals = group.Sum(x => (long)x.Goals)
        });

    private async Task<GoalkeeperTotalsResponse?> GoalkeeperCareerAsync(Guid playerId, CancellationToken ct)
    {
        var editions = await (from source in LinkedSources(playerId).AsNoTracking()
            join edition in db.ChampionshipEditionRecords.AsNoTracking() on source.EditionId equals edition.Id
            where source.AssignedPosition == "Goleiro"
            orderby edition.Year descending, edition.Semester descending, edition.Id
            select new EditionResponse(edition.Id, edition.CompetitionId, edition.Slug, edition.Name, edition.Year,
                edition.Semester, edition.Status.ToString(), edition.TimeZoneId, edition.SourceImageAssetId, edition.SourceCoverAssetId))
            .ToArrayAsync(ct);
        if (editions.Length == 0) return null;
        var total = await GoalkeeperTotals(GoalkeeperFacts(null, playerId)).SingleOrDefaultAsync(ct);
        return new(editions, total?.Played ?? 0, total?.ScoredGames ?? 0, total?.CleanSheets ?? 0,
            total?.GoalsAgainst ?? 0, total?.Goals ?? 0);
    }

    public async Task<PageResponse<GoalkeeperRankingResponse>> GoalkeepersAsync(PlayerResultsRequest request, CancellationToken ct)
    {
        var facts = GoalkeeperFacts(request.EditionId, null);
        var ranking = GoalkeeperTotals(facts).Where(x => x.Played > 0 || x.Goals > 0)
            .OrderByDescending(x => x.Played).ThenBy(x => x.PersonId).ThenBy(x => x.Linked);
        var page = await PageAsync(ranking, request, ct);
        var linkedIds = page.Items.Where(x => x.Linked).Select(x => x.PersonId).ToArray();
        var sourceIds = page.Items.Where(x => !x.Linked).Select(x => x.PersonId).ToArray();
        var people = await ProjectPlayers(db.PlayerRecords.AsNoTracking().Where(x => linkedIds.Contains(x.Id)))
            .ToDictionaryAsync(x => x.Id, ct);
        var sources = await db.SourcePlayerRecords.AsNoTracking().Where(x => sourceIds.Contains(x.Id))
            .Select(x => new { x.Id, x.OriginalName, x.SourceImageAssetId }).ToDictionaryAsync(x => x.Id, ct);
        var played = await facts.Where(x => (x.Present || x.Goals > 0) &&
                ((x.Linked && linkedIds.Contains(x.PersonId)) || (!x.Linked && sourceIds.Contains(x.PersonId))))
            .Select(x => new { x.PersonId, x.Linked, x.EditionId }).Distinct().ToArrayAsync(ct);
        var editionIds = played.Select(x => x.EditionId).Distinct().ToArray();
        var editions = (await db.ChampionshipEditionRecords.AsNoTracking().Where(x => editionIds.Contains(x.Id))
            .ToArrayAsync(ct)).ToDictionary(x => x.Id, EditionDto);
        var editionsByPerson = played.ToLookup(x => (x.PersonId, x.Linked), x => editions[x.EditionId]);
        return new(page.Items.Select(row => new GoalkeeperRankingResponse(
            row.Linked ? people[row.PersonId] : new PlayerResponse(row.PersonId, "", sources[row.PersonId].OriginalName, sources[row.PersonId].SourceImageAssetId),
            new GoalkeeperTotalsResponse(editionsByPerson[(row.PersonId, row.Linked)]
                .OrderByDescending(x => x.Year).ThenByDescending(x => x.Semester).ThenBy(x => x.Id).ToArray(),
                row.Played, row.ScoredGames, row.CleanSheets, row.GoalsAgainst, row.Goals))).ToArray(),
            page.Page, page.PageSize, page.TotalCount);
    }

    private sealed class GoalkeeperFact
    {
        public Guid PersonId { get; init; }
        public bool Linked { get; init; }
        public Guid EditionId { get; init; }
        public bool Present { get; init; }
        public int Goals { get; init; }
        public int? GoalsAgainst { get; init; }
    }

    private sealed class GoalkeeperAggregate
    {
        public Guid PersonId { get; init; }
        public bool Linked { get; init; }
        public long Played { get; init; }
        public long ScoredGames { get; init; }
        public long CleanSheets { get; init; }
        public long GoalsAgainst { get; init; }
        public long Goals { get; init; }
    }
}
