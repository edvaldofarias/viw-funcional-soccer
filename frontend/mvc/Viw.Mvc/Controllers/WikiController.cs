using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Viw.Mvc.Models;
using Viw.Mvc.Services;

namespace Viw.Mvc.Controllers;

public sealed class WikiController(ViwApiClient api, SeoService seo) : PortalController(seo)
{
    [HttpGet("/wiki")]
    public Task<IActionResult> Index([Range(1, 100000)] int page = 1, [StringLength(100)] string? busca = null, Guid? edicao = null, CancellationToken ct = default) =>
        PlayerList("/wiki", page, busca, edicao, ct);
    [HttpGet("/wiki/jogadores")]
    public async Task<IActionResult> Players([Range(1, 100000)] int page = 1, [StringLength(100)] string? busca = null, Guid? edicao = null, CancellationToken ct = default)
        => await PlayerList("/wiki/jogadores", page, busca, edicao, ct);

    private async Task<IActionResult> PlayerList(string path, int page, string? busca, Guid? edicao, CancellationToken ct)
    {
        busca = string.IsNullOrWhiteSpace(busca) ? null : busca.Trim();
        var players = api.PlayersAsync(page, busca, edicao, ct);
        var editions = ViwApiClient.CollectAsync(p => api.EditionsAsync(p, null, ct, 100));
        await Task.WhenAll(players, editions);
        var data = ViwApiClient.Required(await players);
        if (BeyondPage(data)) return Missing();
        var pager = new Pager(path, page, data.PageSize, data.TotalCount, new() { ["busca"] = busca, ["edicao"] = edicao?.ToString("D") });
        return Page("Players", new WikiPlayersPage(data, await editions, busca, edicao, pager), "Jogadores · Wiki VIW", "Encontre os jogadores da VIW pelo nome ou apelido e descubra suas participações entre as copas.", pager.Url(page), busca != null || edicao != null || data.TotalCount == 0, "CollectionPage");
    }
    [HttpGet("/wiki/jogadores/id/{id:guid}")]
    public async Task<IActionResult> ById(Guid id, CancellationToken ct)
    {
        var player = await api.PlayerByIdAsync(id, ct);
        return player is null ? Missing() : RedirectPermanent(PortalRoutes.Player(player.Slug));
    }
    [HttpGet("/wiki/jogadores/{slug}")]
    public async Task<IActionResult> Player(string slug, [Range(1, 100000)] int page = 1, CancellationToken ct = default)
    {
        var player = await api.PlayerAsync(slug, ct);
        if (player is null) return Missing();
        if (slug != player.Player.Slug) return RedirectPermanent(PortalRoutes.Player(player.Player.Slug));
        var historyTask = ViwApiClient.CollectTableAsync(p => api.HistoryAsync(slug, p, ct));
        var connectionsTask = api.PlayerConnectionsAsync(slug, ct);
        var editionsTask = ViwApiClient.CollectAsync(p => api.EditionsAsync(p, null, ct, 100));
        await Task.WhenAll(historyTask, connectionsTask, editionsTask);
        var history = await historyTask;
        var latest = (await editionsTask).FirstOrDefault(x => x.Status == "Archived");
        var currentPodium = history.Items
            .Where(x => x.Edition.Id == latest?.Id && x.FinalPosition is >= 1 and <= 3)
            .MinBy(x => x.FinalPosition);
        var connections = ViwApiClient.Required(await connectionsTask);
        var pager = new Pager(PortalRoutes.Player(player.Player.Slug), page, 20, history.TotalCount);
        if (page > pager.Pages) return Missing();
        return Page("Player", new WikiPlayerPage(player, history, connections, pager, currentPodium), $"{player.Player.Name} · Wiki VIW", $"A trajetória de {player.Player.Name} na VIW: equipes, participações e estatísticas registradas entre as copas.", pager.Url(page), entityType: "ProfilePage");
    }
}
