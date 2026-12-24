using Microsoft.AspNetCore.Mvc;
using Viw.Contracts.Catalog;
using Viw.Mvc.Models;
using Viw.Mvc.Services;

namespace Viw.Mvc.Controllers;

public sealed class HomeController(SeoService seo, InstagramFeedService instagram, ViwApiClient api) : PortalController(seo)
{
    [HttpGet("/")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken, string? previa = null)
    {
        var content = ViwApiClient.Required(await api.HomeAsync(cancellationToken));
        if (!content.Enabled) return Redirect("/campeonatos");
        if (content.LegendsHome || previa == "lendas")
            return await Legends(content, previa == "lendas", cancellationToken);
        var feed = content.Sections.Any(s => s.Key == "gallery" && s.Enabled)
            ? await instagram.GetAsync(content.Instagram, cancellationToken)
            : new InstagramFeed(InstagramFeedStatus.NotConfigured, []);
        return Page("Index", new HomePage(content, feed),
            "VIW Funcional Soccer · Treino, futebol e evolução",
            "Conheça a VIW Funcional Soccer: treinos de futebol, fundamentos, turmas e copas. Acompanhe nossa história e saiba como participar pelo Instagram.", "/");
    }

    private async Task<IActionResult> Legends(HomeContent content, bool preview, CancellationToken ct)
    {
        var players = api.PlayersAsync(1, null, null, ct, 1);
        var candidates = ViwApiClient.CollectAsync(page => api.LegendsAsync(page, ct));
        var ranking = ViwApiClient.CollectAsync(page => api.PlayerPodiumsAsync(page, null, ct));
        var editions = api.EditionsAsync(1, null, ct);
        await Task.WhenAll(players, candidates, ranking, editions);
        var podiums = (await ranking).Where(row => row.Player.Slug.Length > 0)
            .ToDictionary(row => row.Player.Id, row => row.Podium);
        var groups = (await candidates).DistinctBy(p => p.Id)
            .GroupBy(p => HomePage.BestFinish(podiums.GetValueOrDefault(p.Id)))
            .OrderBy(group => group.Key);
        var details = await Task.WhenAll(groups.Select(async group =>
        {
            foreach (var player in group.Shuffle())
            {
                var detail = await api.PlayerAsync(player.Slug, ct);
                if (detail?.Player.ImageAssetId != null && detail.CupsPlayed >= PlayerRequest.LegendsMinimumCups &&
                    HomePage.BestFinish(detail.Podium) == group.Key)
                    return detail;
            }
            return null;
        }));
        var model = new HomePage(content, new InstagramFeed(InstagramFeedStatus.NotConfigured, []))
        {
            PlayerCount = ViwApiClient.Required(await players).TotalCount,
            Legends = details.OfType<PlayerDetailResponse>().ToArray(),
            LatestCup = ViwApiClient.Required(await editions).Items.FirstOrDefault(e => e.Status == "Archived")
        };
        return Page("Legends", model, "Lendas da VIW · Wiki VIW",
            "Busque seu nome ou apelido e reviva jogos, gols, cartões e conquistas nos campeonatos da VIW.", "/", preview);
    }

    [HttpGet("/home/photos/{id:guid}")]
    public async Task<IActionResult> Photo(Guid id, CancellationToken cancellationToken)
    {
        var photo = await api.HomePhotoAsync(id, cancellationToken);
        return photo is null ? NotFound() : File(photo, "image/jpeg");
    }
}
