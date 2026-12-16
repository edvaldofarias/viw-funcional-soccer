using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Viw.Contracts.Catalog;
using Viw.Mvc.Models;
using Viw.Mvc.Services;

namespace Viw.Mvc.Controllers;

public sealed class VersusController(ViwApiClient api, SeoService seo) : PortalController(seo)
{
    private sealed record Campaign(EditionResponse Edition, StandingRow Standing)
    {
        public string Key => $"{Edition.Id:D}:{Standing.Team.Id:D}";
    }

    [HttpGet("/estatisticas/versus")]
    public IActionResult Legacy() => RedirectPermanent("/versus" + Request.QueryString);

    [HttpGet("/versus")]
    public async Task<IActionResult> Index(string? tipo, [StringLength(80)] string? esquerda,
        [StringLength(80)] string? direita, [FromQuery] string?[] extra, CancellationToken ct)
    {
        tipo ??= "equipes";
        if (tipo is not ("equipes" or "jogadores")) return BadRequest("Tipo de comparação inválido.");
        if (extra.Length > VersusPage.MaxSides - 2) return BadRequest("Compare no máximo 8 opções.");
        if (!ModelState.IsValid || extra.Any(x => x?.Length > 80)) return BadRequest("Seleção inválida.");
        string?[] selection = [esquerda, direita, .. extra];
        IReadOnlyList<VersusOption> options;
        var metrics = new List<VersusRow>();
        var matches = new List<VersusMatch>();
        IReadOnlyList<VersusSharedPlayer> sharedPlayers = [];
        IReadOnlyList<VersusSharedTeam> sharedTeams = [];
        VersusSide[] sides = [];
        IReadOnlyList<PlayerResponse>? identities = null;
        string? error = null, note = null;
        var selected = selection.Any(x => !string.IsNullOrEmpty(x));
        var valid = selection.All(x => !string.IsNullOrEmpty(x)) && selection.Distinct().Count() == selection.Length;

        if (tipo == "equipes")
        {
            var editions = await ViwApiClient.CollectAsync(p => api.EditionsAsync(p, null, ct, 100));
            var campaigns = new List<Campaign>();
            foreach (var batch in editions.Chunk(6))
            {
                var overviews = await Task.WhenAll(batch.Select(e => api.CompetitionViewAsync(e.Slug, ct)));
                campaigns.AddRange(batch.Zip(overviews, (e, overview) =>
                    ViwApiClient.Required(overview).Overall.Where(s => s.Played > 0).Select(s => new Campaign(e, s))).SelectMany(x => x));
            }
            options = campaigns.OrderBy(x => x.Standing.Team.Name).ThenByDescending(x => x.Edition.Year)
                .Select(x => new VersusOption(x.Key, $"{x.Standing.Team.Name} · {x.Edition.Name} · {x.Edition.Year}")).ToArray();
            if (selected)
            {
                var chosen = selection.Join(campaigns, key => key, c => c.Key, (_, c) => c).ToArray();
                if (!valid || chosen.Length != selection.Length) error = selection.Length == 2
                    ? "Selecione duas campanhas diferentes." : "Selecione campanhas diferentes em todos os campos.";
                else
                {
                    sides = chosen.Select(c => new VersusSide(c.Standing.Team.Name, $"{c.Edition.Name} · {c.Edition.Year}",
                        "teams", c.Standing.Team.Id, c.Edition.Id)).ToArray();
                    void Add(string label, Func<Campaign, long?> value, bool lower = false) =>
                        metrics.Add(new(label, chosen.Select(value).ToArray(), lower));
                    Add("Posição na edição", c => c.Standing.Position, lower: true);
                    Add("Jogos", c => c.Standing.Played);
                    Add("Vitórias", c => c.Standing.Wins);
                    Add("Empates", c => c.Standing.Draws);
                    Add("Derrotas", c => c.Standing.Losses, true);
                    Add("Gols pró", c => c.Standing.GoalsFor);
                    Add("Gols contra", c => c.Standing.GoalsAgainst, true);
                    Add("Saldo", c => c.Standing.GoalsFor - c.Standing.GoalsAgainst);
                    Add("Pontos", c => 3L * c.Standing.Wins + c.Standing.Draws);
                    var rosters = await Task.WhenAll(chosen.Select(c =>
                        ViwApiClient.CollectAsync(p => api.RosterAsync(c.Edition.Slug, c.Standing.Team.Id, p, ct))));
                    // Roster IDs belong to the edition; only the linked Wiki slug identifies the same player across editions.
                    var teamsByPlayer = rosters.SelectMany((roster, index) => roster
                            .Where(x => x.Statistics?.KnownAppearances > 0 && !string.IsNullOrWhiteSpace(x.Player.Slug))
                            .DistinctBy(x => x.Player.Slug)
                            .Select(x => (x.Player.Slug, Team: sides[index])))
                        .GroupBy(x => x.Slug)
                        .Where(g => g.Count() >= 2)
                        .ToDictionary(g => g.Key, g => g.Select(x => x.Team).ToArray());
                    if (teamsByPlayer.Count > 0)
                    {
                        identities = await ViwApiClient.CollectAsync(p => api.PlayersAsync(p, null, null, ct, 100));
                        sharedPlayers = identities.Where(x => teamsByPlayer.ContainsKey(x.Slug))
                            .Select(x => new VersusSharedPlayer(x, teamsByPlayer[x.Slug]))
                            .OrderByDescending(x => x.Teams.Count).ThenBy(x => x.Player.Name).ToArray();
                    }
                    note = "Somente jogos finalizados entre campanhas selecionadas da mesma edição. Pênaltis não definem vitória no confronto. Gols individuais dependem das súmulas.";
                    foreach (var group in chosen.GroupBy(c => c.Edition.Id).Where(g => g.Count() > 1))
                    {
                        var edition = group.First().Edition;
                        var teams = group.Select(c => c.Standing.Team.Id).ToHashSet();
                        var games = await ViwApiClient.CollectAsync(p => api.MatchesAsync(edition.Slug, p, ct, status: MatchState.Finished, size: 100));
                        var direct = games.Where(m => m.Status == "Finished" &&
                            m.Home != null && m.Away != null && teams.Contains(m.Home.Id) && teams.Contains(m.Away.Id)).DistinctBy(m => m.Id);
                        matches.AddRange(await ReadMatches(edition, direct, sides.Length == 2 ? sides[0].Id : null, null, ct));
                    }
                }
            }
        }
        else
        {
            var players = await ViwApiClient.CollectAsync(p => api.PlayersAsync(p, null, null, ct, 100));
            identities = players;
            options = players.OrderBy(x => x.Name).Select(x => new VersusOption(x.Id.ToString("D"), x.Name)).ToArray();
            if (selected)
            {
                var chosen = selection.Join(players, key => key, x => x.Id.ToString("D"), (_, x) => x).ToArray();
                if (!valid || chosen.Length != selection.Length) error = selection.Length == 2
                    ? "Selecione dois jogadores diferentes." : "Selecione jogadores diferentes em todos os campos.";
                else
                {
                    sides = chosen.Select(x => new VersusSide(x.Name, "Carreira vinculada", "players", x.Id, null)).ToArray();
                    var details = await Task.WhenAll(chosen.Select(async x => ViwApiClient.Required(await api.PlayerAsync(x.Slug, ct))));
                    void Add(string label, Func<PlayerDetailResponse, long?> value, bool lower = false) =>
                        metrics.Add(new(label, details.Select(value).ToArray(), lower));
                    Add("Títulos", x => x.Podium?.Titles);
                    Add("Copas", x => x.CupsPlayed);
                    Add("Jogos", x => x.Results?.Played);
                    Add("Vitórias", x => x.Results?.Wins);
                    Add("Empates", x => x.Results?.Draws);
                    Add("Derrotas", x => x.Results?.Losses, true);
                    Add("Gols", x => x.Statistics.Goals);
                    Add("Cartões amarelos", x => x.Statistics.YellowCards, true);
                    Add("Cartões vermelhos", x => x.Statistics.RedCards, true);
                    var histories = await Task.WhenAll(chosen.Select(x =>
                        ViwApiClient.CollectAsync(p => api.HistoryAsync(x.Slug, p, ct))));
                    var entries = histories.SelectMany((history, index) => history
                        .Select(h => (History: h, Player: chosen[index]))).ToArray();
                    sharedTeams = entries.Where(x => x.History.Statistics?.KnownAppearances > 0)
                        .DistinctBy(x => (x.History.Edition.Id, x.History.Team.Id, x.Player.Id))
                        .GroupBy(x => (x.History.Edition.Id, x.History.Team.Id))
                        .Where(g => g.Count() >= 2)
                        .Select(g => new VersusSharedTeam(g.First().History.Edition, g.First().History.Team,
                            g.Select(x => x.Player).ToArray()))
                        .OrderByDescending(x => x.Players.Count).ThenByDescending(x => x.Edition.Year).ThenBy(x => x.Team.Name).ToArray();
                    var playerIds = chosen.Select(x => x.Id).ToArray();
                    foreach (var group in entries.GroupBy(x => x.History.Edition.Id))
                    {
                        var teams = group.ToLookup(x => x.History.Team.Id, x => x.Player.Id);
                        if (teams.Count < 2 || group.Select(x => x.Player.Id).Distinct().Count() < 2) continue;
                        var edition = group.First().History.Edition;
                        var games = await ViwApiClient.CollectAsync(p => api.MatchesAsync(edition.Slug, p, ct, status: MatchState.Finished, size: 100));
                        var candidates = games.Where(m => m.Status == "Finished" && m.Home != null && m.Away != null &&
                            teams[m.Home.Id].Any(a => teams[m.Away.Id].Any(b => a != b))).DistinctBy(m => m.Id);
                        matches.AddRange(await ReadMatches(edition, candidates, null, playerIds, ct));
                    }
                    note = "Apenas confrontos com presença confirmada de jogadores selecionados em equipes opostas. Ausências de súmula ou presença desconhecida podem deixar jogos de fora; gols dependem dos registros disponíveis.";
                }
            }
        }
        static bool HasEvents(MatchPlayerResponse player) =>
            player.Goals > 0 || player.YellowCards > 0 || player.RedCards > 0;
        if (matches.Any(x => x.Sheet.Any(s => s.PlayerId != null && HasEvents(s))))
        {
            identities ??= await ViwApiClient.CollectAsync(p => api.PlayersAsync(p, null, null, ct, 100));
            var byId = identities.ToDictionary(x => x.Id);
            matches = matches.Select(match => match with
            {
                Sheet = match.Sheet.Select(s => s.PlayerId is not { } id || !HasEvents(s) ? s :
                    byId.TryGetValue(id, out var identity) ? s with { Name = identity.Name } :
                    throw new InvalidDataException("Identidade vinculada indisponível no catálogo de jogadores.")).ToArray()
            }).ToList();
        }
        var directMetrics = sides.Length == 2 && matches.Count > 0
            ? DirectMetrics(matches, tipo, sides[0].Id, sides[1].Id) : [];
        var model = new VersusPage(tipo, options, selection, error, sides, metrics,
            matches.OrderByDescending(x => x.Match.ScheduledAt).ToArray(), directMetrics, note, sharedPlayers, sharedTeams);
        return Page("Index", model, "Versus · VIW", "Compare campanhas e jogadores da VIW.", "/versus", true);
    }

    private async Task<IReadOnlyList<VersusMatch>> ReadMatches(EditionResponse edition, IEnumerable<MatchResponse> games,
        Guid? firstTeam, Guid[]? players, CancellationToken ct)
    {
        var results = new List<VersusMatch>();
        foreach (var batch in games.Chunk(6))
        {
            var sheets = await Task.WhenAll(batch.Select(m =>
                ViwApiClient.CollectAsync(p => api.MatchPlayersAsync(edition.Slug, m.Id, p, ct))));
            foreach (var (match, sheet) in batch.Zip(sheets))
            {
                var team = firstTeam ?? match.Home!.Id;
                if (players is not null)
                {
                    var confirmed = players.Select(id => sheet.Where(x => x.PlayerId == id && x.Appearances == 1 &&
                        (x.TeamId == match.Home!.Id || x.TeamId == match.Away!.Id)).Select(x => x.TeamId).Distinct().ToArray())
                        .Where(ids => ids.Length == 1).Select(ids => ids[0]).Distinct().ToArray();
                    if (confirmed.Length != 2) continue;
                    team = confirmed[0];
                }
                results.Add(new(edition, match,
                    sheet.Count == 0 || !sheet.Any(x => x.TeamId == match.Home!.Id) ||
                    !sheet.Any(x => x.TeamId == match.Away!.Id) ||
                    sheet.Any(x => !x.IsComplete || x.Goals is null || x.YellowCards is null || x.RedCards is null),
                    team, sheet));
            }
        }
        return results;
    }

    private static IReadOnlyList<VersusMetric> DirectMetrics(IReadOnlyList<VersusMatch> matches, string type, Guid firstId, Guid secondId)
    {
        var known = matches.Where(x => x.Match.HomeScore != null && x.Match.AwayScore != null).ToArray();
        var wins = known.Count(x => x.FirstTeamId == x.Match.Home!.Id
            ? x.Match.HomeScore > x.Match.AwayScore : x.Match.AwayScore > x.Match.HomeScore);
        var losses = known.Count(x => x.FirstTeamId == x.Match.Home!.Id
            ? x.Match.HomeScore < x.Match.AwayScore : x.Match.AwayScore < x.Match.HomeScore);
        var draws = known.Length - wins - losses;
        string Results(int value) => known.Length == 0 ? "—" : value + (known.Length == matches.Count ? "" : "*");
        string MatchGoals(bool first)
        {
            if (known.Length == 0) return "—";
            var total = known.Sum(x => (long)((x.FirstTeamId == x.Match.Home!.Id) == first
                ? x.Match.HomeScore!.Value : x.Match.AwayScore!.Value));
            return total + (known.Length == matches.Count ? "" : "*");
        }
        string SheetTotal(bool first, Func<MatchPlayerResponse, int?> field)
        {
            long total = 0;
            var available = false;
            var partial = false;
            foreach (var item in matches)
            {
                var team = first ? item.FirstTeamId :
                    item.FirstTeamId == item.Match.Home!.Id ? item.Match.Away!.Id : item.Match.Home!.Id;
                var rows = item.Sheet.Where(x => x.TeamId == team &&
                    (type == "equipes" || x.PlayerId == (first ? firstId : secondId))).ToArray();
                if (rows.Length == 0) partial = true;
                foreach (var row in rows)
                {
                    if (field(row) is { } value) { total += value; available = true; }
                    else partial = true;
                    if (!row.IsComplete) partial = true;
                }
            }
            return available ? total + (partial ? "*" : "") : "—";
        }
        var metrics = new List<VersusMetric>
        {
            new("Vitórias", Results(wins), Results(losses)),
            new("Empates", Results(draws), Results(draws)),
            new("Gols nos confrontos", type == "equipes" ? MatchGoals(true) : SheetTotal(true, x => x.Goals),
                type == "equipes" ? MatchGoals(false) : SheetTotal(false, x => x.Goals)),
            new("Cartões amarelos", SheetTotal(true, x => x.YellowCards), SheetTotal(false, x => x.YellowCards), true),
            new("Cartões vermelhos", SheetTotal(true, x => x.RedCards), SheetTotal(false, x => x.RedCards), true)
        };
        return metrics;
    }
}
