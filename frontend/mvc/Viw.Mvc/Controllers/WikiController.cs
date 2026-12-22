using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Viw.Contracts.Catalog;
using Viw.Mvc.Models;
using Viw.Mvc.Services;

namespace Viw.Mvc.Controllers;

public sealed class WikiController(ViwApiClient api, SeoService seo, PlayerRatingsClient ratings) : PortalController(seo)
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
    [HttpPost("/wiki/jogadores/{id:guid}/relatar"), ValidateAntiForgeryToken, EnableRateLimiting("wiki-report")]
    [RequestFormLimits(ValueLengthLimit = 20000, ValueCountLimit = 12)]
    public async Task<IActionResult> Report(Guid id, [FromServices] IHttpClientFactory clients,
        [FromServices] IConfiguration config, [FromServices] ILogger<WikiController> logger, CancellationToken ct)
    {
        var player = await api.PlayerByIdAsync(id, ct);
        if (player is null) return Missing();
        var report = new WikiReportRequest();
        await TryUpdateModelAsync(report, "");
        if (!WikiReportRequest.Categories.Contains(report.Category))
            ModelState.AddModelError(nameof(report.Category), "Selecione uma opção válida.");
        if (ModelState.IsValid)
        {
            try
            {
                using var client = clients.CreateClient("visits");
                client.DefaultRequestHeaders.Add("X-Viw-Visits", config["Visits:Key"]);
                using var response = await client.PostAsJsonAsync($"internal/wiki-reports/{id:D}", report, ct);
                response.EnsureSuccessStatusCode();
                TempData["WikiReportSent"] = player.Id;
                return Redirect(PortalRoutes.Player(player.Slug) + "#relatar");
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException && !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha ao enviar relato da Wiki para {PlayerId}.", id);
                ModelState.AddModelError("", "Não foi possível confirmar o envio. Tente novamente mais tarde.");
                Response.StatusCode = 503;
            }
        }
        else Response.StatusCode = 400;
        ViewData["Report"] = report;
        return await Player(player.Slug, ct: ct);
    }

    [HttpGet("/wiki/jogadores/{slug}")]
    public async Task<IActionResult> Player(string slug, [Range(1, 100000)] int page = 1, CancellationToken ct = default)
    {
        var player = await api.PlayerAsync(slug, ct);
        if (player is null) return Missing();
        if (slug != player.Player.Slug) return RedirectPermanent(PortalRoutes.Player(player.Player.Slug));
        Response.Headers.CacheControl = "private, no-store";
        var ratingsTask = ratings.GetAsync(player.Player.Id, User, ct);
        var historyTask = ViwApiClient.CollectTableAsync(p => api.HistoryAsync(slug, p, ct));
        var connectionsTask = api.PlayerConnectionsAsync(slug, ct);
        var editionsTask = ViwApiClient.CollectAsync(p => api.EditionsAsync(p, null, ct, 100));
        await Task.WhenAll(historyTask, connectionsTask, editionsTask, ratingsTask);
        var history = await historyTask;
        var latest = (await editionsTask).FirstOrDefault(x => x.Status == "Archived");
        var currentPodium = history.Items
            .Where(x => x.Edition.Id == latest?.Id && x.FinalPosition is >= 1 and <= 3)
            .MinBy(x => x.FinalPosition);
        var connections = ViwApiClient.Required(await connectionsTask);
        var pager = new Pager(PortalRoutes.Player(player.Player.Slug), page, 20, history.TotalCount);
        if (page > pager.Pages) return Missing();
        return Page("Player", new WikiPlayerPage(player, history, connections, pager, currentPodium, await ratingsTask, ratings.LoginEnabled), $"{player.Player.Name} · Wiki VIW", $"A trajetória de {player.Player.Name} na VIW: equipes, participações e estatísticas registradas entre as copas.", pager.Url(page), entityType: "ProfilePage");
    }
}
