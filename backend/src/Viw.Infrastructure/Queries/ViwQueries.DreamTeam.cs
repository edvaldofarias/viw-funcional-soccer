using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Infrastructure.Statistics;

namespace Viw.Infrastructure.Queries;

public sealed partial class ViwQueries
{
    public async Task<DreamTeamResponse> DreamTeamAsync(CancellationToken ct)
    {
        var weights = new DreamTeamWeights(Goal: 2, Yellow: -1, Red: -3, FirstWin: 3, KnockoutWin: 6,
            Title: 20, RunnerUp: 12, Third: 6, Award: 5);
        var sources = await (from source in db.SourcePlayerRecords.AsNoTracking()
            join link in db.PlayerIdentityLinkRecords.AsNoTracking().Where(x => x.UnlinkedAt == null)
                on source.Id equals link.SourcePlayerId into links
            from link in links.DefaultIfEmpty()
            join player in db.PlayerRecords.AsNoTracking() on link.PlayerId equals player.Id into players
            from player in players.DefaultIfEmpty()
            select new
            {
                source.Id, Goalkeeper = source.AssignedPosition == "Goleiro",
                Player = player != null
                    ? new PlayerResponse(player.Id, player.Slug, player.DisplayName, player.OfficialImageId)
                    : new PlayerResponse(source.Id, "", source.OriginalName, source.SourceImageAssetId)
            }).ToArrayAsync(ct);

        var results = await ResultFacts(null, null).GroupBy(x => x.SourcePlayerId)
            .Select(g => new { Id = g.Key, Games = g.Count(x => x.Present), Goals = g.Sum(x => (long)x.Goals) })
            .ToDictionaryAsync(x => x.Id, ct);
        Task<Dictionary<Guid, int>> Wins(PlayerResultsPhase phase) =>
            ResultFacts(null, phase).Where(x => x.Margin > 0).GroupBy(x => x.SourcePlayerId)
                .Select(g => new { Id = g.Key, Wins = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Wins, ct);
        var first = await Wins(PlayerResultsPhase.First);
        var knockout = await Wins(PlayerResultsPhase.Knockout);
        var cards = (await new PlayerDisciplineReader(db).ReadAsync(db.SourcePlayerRecords, ct))
            .ToDictionary(x => x.SourcePlayerId);
        var podiums = (await PodiumRankingAsync(null, ct)).ToDictionary(x => x.Player.Id, x => x.Podium);
        var editorial = await PublicAwardGrants().Where(x => x.SourcePlayerId != null)
            .Select(x => x.SourcePlayerId!.Value).ToArrayAsync(ct);
        var scorers = await AutomaticTopScorersAsync(db.ChampionshipEditionRecords, ct);
        var awards = editorial.Concat(scorers.Select(x => x.Award.SourcePlayerId!.Value)).CountBy(id => id)
            .ToDictionary();

        var ranking = new List<DreamTeamPlayer>();
        foreach (var person in sources.GroupBy(x => x.Player))
        {
            var games = person.Sum(x => results.GetValueOrDefault(x.Id)?.Games ?? 0);
            var goals = person.Sum(x => results.GetValueOrDefault(x.Id)?.Goals ?? 0);
            if (games == 0 && goals == 0) continue;
            var keeperGames = person.Where(x => x.Goalkeeper).Sum(x => results.GetValueOrDefault(x.Id)?.Games ?? 0);
            var keeper = games == 0 ? person.All(x => x.Goalkeeper) : keeperGames > games - keeperGames;
            var yellow = person.Sum(x => cards[x.Id].YellowCards);
            var red = person.Sum(x => cards[x.Id].RedCards);
            var firstWins = person.Sum(x => first.GetValueOrDefault(x.Id));
            var knockoutWins = person.Sum(x => knockout.GetValueOrDefault(x.Id));
            var podium = podiums.GetValueOrDefault(person.Key.Id) ?? new PlayerPodiumResponse(0, 0, 0);
            var prizes = person.Sum(x => awards.GetValueOrDefault(x.Id));
            var points = goals * weights.Goal + yellow * weights.Yellow + red * weights.Red +
                firstWins * weights.FirstWin + knockoutWins * weights.KnockoutWin +
                podium.Titles * weights.Title + podium.RunnersUp * weights.RunnerUp +
                podium.ThirdPlaces * weights.Third + prizes * weights.Award;
            ranking.Add(new(person.Key, keeper, goals, yellow, red, firstWins, knockoutWins, podium, prizes, points));
        }

        var ordered = ranking.OrderByDescending(x => x.Points).ThenByDescending(x => x.Podium.Titles)
            .ThenByDescending(x => x.KnockoutWins).ThenByDescending(x => x.Goals)
            .ThenBy(x => x.Player.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Player.Id).ToArray();
        var keepers = ordered.Where(x => x.Goalkeeper).Take(6).ToArray();
        var outfield = ordered.Where(x => !x.Goalkeeper).Take(30).ToArray();
        return new(weights, Enumerable.Range(0, 3).Select(i =>
            keepers.Skip(i * 2).Take(2).Concat(outfield.Skip(i * 10).Take(10)).ToArray()).ToArray());
    }
}
