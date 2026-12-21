using Microsoft.AspNetCore.Mvc;
using Viw.Mvc.Models;
using Viw.Mvc.Services;

namespace Viw.Mvc.Controllers;

public sealed class HomeController(SeoService seo, InstagramFeedService instagram, ViwApiClient api) : PortalController(seo)
{
    [HttpGet("/")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var content = ViwApiClient.Required(await api.HomeAsync(cancellationToken));
        if (!content.Enabled) return Redirect("/campeonatos");
        var feed = content.Sections.Any(s => s.Key == "gallery" && s.Enabled)
            ? await instagram.GetAsync(content.Instagram, cancellationToken)
            : new InstagramFeed(InstagramFeedStatus.NotConfigured, []);
        return Page("Index", new HomePage(content, feed),
            "VIW Funcional Soccer · Treino, futebol e evolução",
            "Conheça a VIW Funcional Soccer: treinos de futebol, fundamentos, turmas e copas. Acompanhe nossa história e saiba como participar pelo Instagram.", "/");
    }

    [HttpGet("/home/photos/{id:guid}")]
    public async Task<IActionResult> Photo(Guid id, CancellationToken cancellationToken)
    {
        var photo = await api.HomePhotoAsync(id, cancellationToken);
        return photo is null ? NotFound() : File(photo, "image/jpeg");
    }
}
