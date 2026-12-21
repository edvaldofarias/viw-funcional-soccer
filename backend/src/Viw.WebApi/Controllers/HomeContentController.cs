using Microsoft.AspNetCore.Mvc;
using Viw.Application.Admin;
using Viw.Contracts.Catalog;

namespace Viw.WebApi.Controllers;

/// <summary>Conteúdo institucional publicado.</summary>
[Route("api/v1/home"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HomeContentController(IAdminService service) : ReadControllerBase
{
    /// <summary>Retorna a configuração pública sem textos, listas ou contatos ocultos.</summary>
    /// <remarks>Quando Enabled é falso o portal redireciona a raiz para Campeonatos.</remarks>
    /// <response code="200">Conteúdo publicado na ordem definida no Admin.</response>
    [HttpGet, ProducesResponseType<HomeContent>(StatusCodes.Status200OK)]
    public Task<HomeContent> Get(CancellationToken ct) => service.HomeAsync(true, ct);

    /// <summary>Obtém o JPEG de uma unidade ou professor visível na Home.</summary>
    /// <remarks>O identificador muda quando a imagem é substituída.</remarks>
    /// <param name="id">Identificador da foto publicada.</param>
    /// <param name="ct">Cancelamento da consulta.</param>
    /// <response code="200">Foto enquadrada em JPEG.</response>
    /// <response code="404">Foto inexistente ou oculta.</response>
    [HttpGet("photos/{id:guid}"), ProducesResponseType<byte[]>(200, "image/jpeg")]
    public async Task<IActionResult> Photo(Guid id, CancellationToken ct) =>
        await service.HomePhotoAsync(id, true, ct) is { } bytes ? File(bytes, "image/jpeg") : NotFound();
}
