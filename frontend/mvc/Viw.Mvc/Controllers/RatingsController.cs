using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc;
using Viw.Contracts.Catalog;
using Viw.Mvc.Models;
using Viw.Mvc.Services;

namespace Viw.Mvc.Controllers;

[AutoValidateAntiforgeryToken, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RatingsController(PlayerRatingsClient ratings, ViwApiClient api, SeoService seo) : PortalController(seo)
{
    [HttpPost("/wiki/jogadores/{id:guid}/entrar")]
    public async Task<IActionResult> Login(Guid id, CancellationToken ct)
    {
        if (!ratings.LoginEnabled) return StatusCode(503);
        var player = await api.PlayerByIdAsync(id, ct);
        if (player is null) return Missing();
        return Challenge(new AuthenticationProperties { RedirectUri = PortalRoutes.Player(player.Slug) + "#avaliacoes" },
            GoogleDefaults.AuthenticationScheme);
    }

    [HttpGet("/conta/google/falha")]
    public IActionResult LoginFailed()
    {
        Response.StatusCode = 400;
        return Page("PortalError", new PortalError(400, "Login não concluído", "Volte ao perfil do jogador e tente entrar novamente com o Google."),
            "Login não concluído", "Não foi possível confirmar a conta Google.", "/conta/google/falha", true);
    }

    [HttpPost("/wiki/jogadores/{id:guid}/sair")]
    public async Task<IActionResult> Logout(Guid id)
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect(PortalRoutes.Player(id) + "#avaliacoes");
    }

    [HttpPost("/wiki/jogadores/{id:guid}/avaliar")]
    public async Task<IActionResult> Vote(Guid id, [FromForm] PlayerScores scores, CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true) return Unauthorized();
        if (!ratings.LoginEnabled) return StatusCode(503);
        var form = await Request.ReadFormAsync(ct);
        string[] fields = [nameof(scores.Group), nameof(scores.Skill), nameof(scores.Pressure),
            nameof(scores.Effort), nameof(scores.FairPlay), nameof(scores.Vision)];
        if (fields.Any(field => form[field].Count != 1)) return BadRequest("Informe uma nota por critério.");
        var player = await api.PlayerByIdAsync(id, ct);
        if (player is null) return Missing();
        await ratings.SaveAsync(id, User, scores, ct);
        TempData["RatingSaved"] = id;
        return Redirect(PortalRoutes.Player(player.Slug) + "#avaliacoes");
    }
}
