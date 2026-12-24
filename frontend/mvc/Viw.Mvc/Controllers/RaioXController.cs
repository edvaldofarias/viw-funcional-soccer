using Microsoft.AspNetCore.Mvc;
using Viw.Mvc.Services;

namespace Viw.Mvc.Controllers;

public sealed class RaioXController(ViwApiClient api, SeoService seo) : PortalController(seo)
{
    [HttpGet("/raio-x")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var ranking = await api.RaioXRankingAsync(ct);
        if (ranking is null) return Missing();
        return Page("Index", ranking, "RAIO-X",
            "Os maiores artilheiros e os goleiros com mais jogos na história da VIW.", "/raio-x");
    }

    [HttpGet("/raio-x/jogadores/{id:guid}")]
    public Task<IActionResult> Player(Guid id, CancellationToken ct) => Profile(id, sourceRegistration: false, ct);

    [HttpGet("/raio-x/cadastros/{id:guid}")]
    public Task<IActionResult> Registration(Guid id, CancellationToken ct) => Profile(id, sourceRegistration: true, ct);

    private async Task<IActionResult> Profile(Guid id, bool sourceRegistration, CancellationToken ct)
    {
        var profile = await api.RaioXProfileAsync(id, sourceRegistration, ct);
        if (profile is null) return Missing();
        return Page("Profile", profile, $"{profile.Player.Name} · RAIO-X",
            $"Conheça as edições, os recordes e os confrontos de {profile.Player.Name} na VIW.",
            PortalRoutes.RaioXProfile(id, sourceRegistration), sourceRegistration);
    }
}
