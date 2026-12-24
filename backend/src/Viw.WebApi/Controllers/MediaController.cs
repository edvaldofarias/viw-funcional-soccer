using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Viw.Contracts.Catalog;
using Viw.Infrastructure.Imports;
using Viw.Infrastructure.Persistence;
using Viw.Infrastructure.Queries;

namespace Viw.WebApi.Controllers;

/// <summary>Imagens das entidades públicas: prioriza o storage próprio e redireciona para a origem cadastrada quando indisponível.</summary>
[ApiController, Route("api/media")]
public sealed class MediaController(ViwDbContext db, MediaReader reader, IOptions<MediaOptions> options) : ControllerBase
{
    /// <summary>Arte da seleção confirmada do campeonato.</summary>
    [HttpGet("selections/{id:guid}"), ResponseCache(NoStore = true)]
    public async Task<IActionResult> Selection(Guid id, [FromServices] Viw.Application.Admin.IAdminService service, CancellationToken ct) =>
        await service.SelectionPhotoAsync(id, true, ct) is { } bytes ? File(bytes, "image/jpeg") : NotFound();

    /// <summary>URLs temporárias de leitura na ordem das referências públicas, sem expor as origens alternativas.</summary>
    [HttpPost("links"), ResponseCache(NoStore = true), RequestSizeLimit(65536)]
    public async Task<ActionResult<string?[]>> Links([FromBody] MediaReference[] items, [FromServices] IMemoryCache cache, CancellationToken ct)
    {
        if (options.Value.Driver != "R2") return NotFound();
        if (items.Length is < 1 or > 256 || items.Any(x => x is null || x.Kind is not ("players" or "sourceplayers" or "teams" or "editions")
            && x != MediaReference.GoldenBall && x != MediaReference.GoldenGlove))
            return BadRequest();
        var photos = await new MediaCatalog(db).ResolveAsync(items, ct);
        string? StorageKey(MediaReference item) =>
            item == MediaReference.GoldenBall ? "bola-de-ouro-5074e6606139e23d35dd9a8baca2a6e7778c0b3986e219d5d763fe42e7eec895.png" :
            item == MediaReference.GoldenGlove ? "luva-de-ouro-629f72d710c664229e9729840a6153195384415025b810d17f8d02679e98b88b.png" :
            photos.GetValueOrDefault(item)?.Key;
        return items.Select(item => StorageKey(item) is { } key
            ? cache.GetOrCreate(("media", key), entry => {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
                return reader.Sign(key);
            }) : null).ToArray();
    }

    /// <summary>Entrega arquivo local ou redireciona para o R2; Firebase como alternativa e 404 sem imagem.</summary>
    /// <remarks>kind aceita players, teams ou editions. editionId seleciona a foto histórica do jogador; cover seleciona a capa da edição. Não aceita URLs ou chaves de arquivo fornecidas pelo cliente.</remarks>
    [HttpGet("{kind}/{id:guid}")]
    public async Task<IActionResult> Get(string kind, Guid id, Guid? editionId, bool cover = false, CancellationToken ct = default, bool original = false)
    {
        var item = new MediaReference(kind, id, editionId, cover);
        var photos = await new MediaCatalog(db).ResolveAsync([item], ct);
        if (!photos.TryGetValue(item, out var asset)) return NotFound();
        if (!original && asset.Key is { } key) {
            if (options.Value.Driver == "R2") {
                Response.Headers.CacheControl = "no-store";
                return Redirect(reader.Sign(key));
            }
            try {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(2));
                var bytes = await reader.ReadAsync(key, timeout.Token);
                if (bytes != null && asset.ContentType is not null && MediaImportService.Detect(bytes).ContentType == asset.ContentType) {
                    Response.Headers.CacheControl = "public,max-age=300";
                    Response.Headers["X-VIW-Image-Source"] = "storage";
                    return File(bytes, asset.ContentType);
                }
            } catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested) { /* A origem permanece disponível durante falha do storage. */ }
        }
        if (Uri.TryCreate(asset.Source, UriKind.Absolute, out var uri) && uri.Scheme == "https" && options.Value.AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)) {
            Response.Headers.CacheControl = "no-store";
            Response.Headers["X-VIW-Image-Source"] = "firebase";
            return Redirect(uri.AbsoluteUri);
        }
        return NotFound();
    }
}
