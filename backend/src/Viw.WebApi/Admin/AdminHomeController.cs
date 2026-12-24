using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Viw.Application.Admin;
using Viw.Contracts.Admin;
using Viw.Contracts.Catalog;

namespace Viw.WebApi.Admin;

/// <summary>Configuração institucional exclusiva de administradores.</summary>
[ApiController, Route("api/admin/home"), Authorize(Policy = AdminSetup.OwnerPolicy), AutoValidateAntiforgeryToken]
public sealed class AdminHomeController(IAdminService service) : ControllerBase
{
    /// <summary>Consulta a disponibilidade e a versão do RAIO-X.</summary>
    [HttpGet("~/api/admin/raio-x")]
    public Task<RaioXSettings> RaioX(CancellationToken ct) => service.RaioXSettingsAsync(ct);

    /// <summary>Altera apenas a exibição do RAIO-X.</summary>
    [HttpPut("~/api/admin/raio-x")]
    public Task<RaioXSettings> SaveRaioX(RaioXSettings settings, CancellationToken ct) =>
        service.SaveRaioXSettingsAsync(settings, User.FindFirstValue(ClaimTypes.NameIdentifier)!, ct);

    /// <summary>Obtém a edição completa, incluindo seções desativadas.</summary>
    [HttpGet]
    public Task<HomeContent> Get(CancellationToken ct) => service.HomeAsync(false, ct);

    /// <summary>Publica a página inteira de forma atômica, conferindo a versão atual.</summary>
    [HttpPut, RequestSizeLimit(16 * 1024 * 1024)]
    public Task<HomeContent> Save(HomeContent content, CancellationToken ct) =>
        service.SaveHomeAsync(content, User.FindFirstValue(ClaimTypes.NameIdentifier)!, ct);

    /// <summary>Prévia de foto, inclusive de uma seção oculta.</summary>
    [HttpGet("photos/{id:guid}")]
    public async Task<IActionResult> Photo(Guid id, CancellationToken ct) =>
        await service.HomePhotoAsync(id, false, ct) is { } bytes ? File(bytes, "image/jpeg") : NotFound();
}
