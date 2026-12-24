using Microsoft.AspNetCore.Mvc;
using Viw.Application.Admin;
using Viw.Application.Queries;
using Viw.Contracts.Catalog;

namespace Viw.WebApi.Controllers;

/// <summary>Rankings e perfis históricos do RAIO-X.</summary>
[Route("api/v1/raio-x"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RaioXController(IViwQueries queries, IAdminService admin) : ReadControllerBase
{
    /// <summary>Informa se o RAIO-X está disponível no portal.</summary>
    /// <remarks>Permanece disponível mesmo quando os rankings e perfis estão ocultos.</remarks>
    /// <response code="200">Estado de publicação do RAIO-X.</response>
    [HttpGet("visibility"), ProducesResponseType<RaioXVisibility>(StatusCodes.Status200OK)]
    public async Task<RaioXVisibility> Visibility(CancellationToken ct) =>
        new((await admin.RaioXSettingsAsync(ct)).Enabled);

    /// <summary>Retorna até dez artilheiros por gols e dez goleiros por jogos confirmados.</summary>
    /// <remarks>Considera partidas encerradas. Vínculos ativos consolidam edições; cadastros sem vínculo ficam separados.</remarks>
    /// <response code="200">Rankings de artilheiros e goleiros, possivelmente vazios.</response>
    [HttpGet]
    [ProducesResponseType<RaioXRankingResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RaioXRankingResponse>> Index(CancellationToken ct) =>
        (await Visibility(ct)).Enabled ? Ok(await queries.RaioXRankingAsync(ct)) : NotFound();

    /// <summary>Retorna o perfil, as edições e os confrontos documentados de uma identidade.</summary>
    /// <remarks>Gols sofridos usam o placar inteiro da equipe, sem atribuição individual por minuto.</remarks>
    /// <param name="id">GUID da identidade canônica do jogador.</param>
    /// <param name="ct">Token de cancelamento da requisição.</param>
    /// <response code="200">Perfil da identidade e seus dados históricos conhecidos.</response>
    /// <response code="404">Identidade inexistente ou sem jogos e gols registrados.</response>
    [HttpGet("players/{id:guid}")]
    [ProducesResponseType<RaioXProfileResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RaioXProfileResponse>> Player(Guid id, CancellationToken ct) =>
        (await Visibility(ct)).Enabled ? Found(await queries.RaioXProfileAsync(id, sourceRegistration: false, ct)) : NotFound();

    /// <summary>Retorna o recorte de um cadastro de edição sem identidade vinculada.</summary>
    /// <remarks>Não consolida pessoas por nome. Quando há vínculo ativo, use a rota da identidade canônica.</remarks>
    /// <param name="id">GUID do cadastro de origem do jogador na edição.</param>
    /// <param name="ct">Token de cancelamento da requisição.</param>
    /// <response code="200">Perfil limitado ao cadastro de origem.</response>
    /// <response code="404">Cadastro inexistente, vinculado ou sem jogos e gols registrados.</response>
    [HttpGet("registrations/{id:guid}")]
    [ProducesResponseType<RaioXProfileResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RaioXProfileResponse>> Registration(Guid id, CancellationToken ct) =>
        (await Visibility(ct)).Enabled ? Found(await queries.RaioXProfileAsync(id, sourceRegistration: true, ct)) : NotFound();
}
