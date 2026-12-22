using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Domain.Competition;
using Viw.Domain.Competition.Enum;

namespace Viw.Infrastructure.Queries;

public sealed partial class ViwQueries
{
    private sealed class ResultFact
    {
        public Guid SourcePlayerId { get; init; }
        public Guid EditionId { get; init; }
        public bool Present { get; init; }
        public bool Absent { get; init; }
        public DateTimeOffset? ScheduledAt { get; init; }
        public bool HasBothTeams { get; init; }
        public int Goals { get; init; }
        public int? Margin { get; init; }
    }

    private IQueryable<ResultFact> ResultFacts(Guid? editionId, PlayerResultsPhase? phase)
    {
        var matches = db.MatchRecords.AsNoTracking().Where(x => x.Status == MatchStatus.Finished);
        var byPhase = phase != null;
        if (byPhase)
        {
            var phases = db.CompetitionPhaseRecords;
            var knockout = phase == PlayerResultsPhase.Knockout;
            var phaseIds = phases.Where(p => phases.Any(earlier =>
                earlier.EditionId == p.EditionId && earlier.SortOrder < p.SortOrder) == knockout).Select(p => p.Id);
            matches = matches.Where(x => x.PhaseId != null && phaseIds.Contains(x.PhaseId.Value) &&
                x.HomeScore != null && x.AwayScore != null);
        }
        return from fact in db.PlayerMatchStatisticsRecords.AsNoTracking()
            join match in matches on fact.MatchId equals match.Id
            where (editionId == null || fact.EditionId == editionId) &&
                (!byPhase || fact.Appearances == 1 && (fact.TeamEntryId == match.HomeTeamId || fact.TeamEntryId == match.AwayTeamId))
            let homeMargin = byPhase && match.HomeScore == match.AwayScore && match.HomePenalties >= 0 && match.AwayPenalties >= 0
                ? match.HomePenalties - match.AwayPenalties : match.HomeScore - match.AwayScore
            select new ResultFact
            {
                SourcePlayerId = fact.SourcePlayerId,
                EditionId = fact.EditionId,
                Present = fact.Appearances == 1,
                Absent = fact.Appearances == 0,
                ScheduledAt = match.ScheduledAt,
                HasBothTeams = match.HomeTeamId != null && match.AwayTeamId != null && match.HomeTeamId != match.AwayTeamId,
                Goals = fact.Goals ?? 0,
                Margin = fact.TeamEntryId == match.HomeTeamId ? homeMargin :
                    fact.TeamEntryId == match.AwayTeamId ? -homeMargin : null
            };
    }

    public Task<PageResponse<PlayerResultsRankingResponse>> PlayerResultsAsync(PlayerResultsRankingRequest request, CancellationToken ct) =>
        PlayerResultsAsync(request, rankByGoals: false, ct);

    private async Task<PageResponse<PlayerResultsRankingResponse>> PlayerResultsAsync(
        PlayerResultsRankingRequest request, bool rankByGoals, CancellationToken ct)
    {
        // Cada cadastro tem no máximo um vínculo ativo e cada pessoa tem no máximo um cadastro por edição.
        var facts = from fact in ResultFacts(request.EditionId, request.Phase)
            join link in db.PlayerIdentityLinkRecords.AsNoTracking().Where(x => x.UnlinkedAt == null)
                on fact.SourcePlayerId equals link.SourcePlayerId into links
            from link in links.DefaultIfEmpty()
            select new
            {
                PersonId = link != null ? link.PlayerId : fact.SourcePlayerId,
                Linked = link != null,
                fact.EditionId, fact.Present, fact.Goals, fact.Margin, fact.Absent, fact.ScheduledAt, fact.HasBothTeams
            };
        var ranking = facts.GroupBy(x => new { x.PersonId, x.Linked }).Select(group => new
        {
            group.Key.PersonId, group.Key.Linked, Played = group.LongCount(x => x.Present),
            Wins = group.Count(x => x.Present && x.Margin > 0), Draws = group.Count(x => x.Present && x.Margin == 0),
            Losses = group.Count(x => x.Present && x.Margin < 0),
            Goals = group.Sum(x => (long)x.Goals), HatTricks = group.Count(x => x.Goals >= 3)
        }).Where(x => x.Played > 0 || x.Goals > 0);
        var ordered = rankByGoals
            ? ranking.Where(x => x.Goals > 0).OrderByDescending(x => x.Goals)
            : ranking.OrderByDescending(x => x.Wins);
        var page = await PageAsync(ordered.ThenByDescending(x => x.Played).ThenBy(x => x.PersonId), request, ct);
        var linkedIds = page.Items.Where(x => x.Linked).Select(x => x.PersonId).ToArray();
        var sourceIds = page.Items.Where(x => !x.Linked).Select(x => x.PersonId).ToArray();
        var people = (await ProjectPlayers(db.PlayerRecords.AsNoTracking().Where(x => linkedIds.Contains(x.Id))).ToArrayAsync(ct))
            .ToDictionary(x => x.Id);
        var sources = await db.SourcePlayerRecords.AsNoTracking().Where(x => sourceIds.Contains(x.Id))
            .Select(x => new { x.Id, x.OriginalName, x.SourceImageAssetId }).ToDictionaryAsync(x => x.Id, ct);
        var pageFacts = facts.Where(x => (x.Linked && linkedIds.Contains(x.PersonId)) || (!x.Linked && sourceIds.Contains(x.PersonId)));
        var played = await pageFacts.Where(x => x.Present || x.Goals > 0)
            .Select(x => new { x.PersonId, x.EditionId }).Distinct().ToArrayAsync(ct);
        var streaks = new Dictionary<(Guid, bool), (int? Unbeaten, int? Winless)>();
        if (request.IncludeStreaks)
        {
            var games = await pageFacts.Where(x => !x.Absent)
                .Select(x => new { x.PersonId, x.Linked, x.ScheduledAt, Margin = x.Present && x.HasBothTeams ? x.Margin : null })
                .ToArrayAsync(ct);
            foreach (var group in games.GroupBy(x => (x.PersonId, x.Linked)))
            {
                var results = group.Select(x => (x.ScheduledAt, x.Margin)).ToArray();
                streaks.Add(group.Key, (LongestUnbeaten(results), LongestStreak(results, x => x <= 0, x => x < 0)));
            }
        }
        var editionIds = played.Select(x => x.EditionId).Distinct().ToArray();
        var editions = (await db.ChampionshipEditionRecords.AsNoTracking().Where(x => editionIds.Contains(x.Id)).ToArrayAsync(ct))
            .ToDictionary(x => x.Id, EditionDto);
        var editionsByPerson = played.ToLookup(x => x.PersonId, x => editions[x.EditionId]);
        return new(page.Items.Select(row => new PlayerResultsRankingResponse(
            row.Linked ? people[row.PersonId] : new PlayerResponse(row.PersonId, "", sources[row.PersonId].OriginalName, sources[row.PersonId].SourceImageAssetId),
            new PlayerResultsResponse(row.Played, row.Wins, row.Draws, row.Losses),
            editionsByPerson[row.PersonId].OrderByDescending(x => x.Year).ThenByDescending(x => x.Semester).ThenBy(x => x.Id).ToArray(),
            row.Goals, row.HatTricks, streaks.GetValueOrDefault((row.PersonId, row.Linked)).Unbeaten,
            streaks.GetValueOrDefault((row.PersonId, row.Linked)).Winless)).ToArray(),
            page.Page, page.PageSize, page.TotalCount);
    }
}
