using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Viw.Contracts.Catalog;
using Viw.Mvc.Services;

namespace Viw.Mvc.Filters;

/// <summary>Resolve em lote apenas as imagens usadas na página ou no fragmento Razor.</summary>
public sealed partial class MediaLinkFilter(ViwApiClient api, ILogger<MediaLinkFilter> logger) : IAsyncResultFilter
{
    [GeneratedRegex("""(?<=\s)(src|data-media-placeholder)="(/imagens/(players|sourceplayers|teams|editions)/([0-9a-f-]{36})(?:\?(?:editionId=([0-9a-f-]{36})|(cover=true)))?|/images/(bola|luva)-de-ouro(?:\.[a-z0-9]+)?\.png(?:\?v=[\w-]+)?)"(?=\s|/?>)""")]
    private static partial Regex ImageAttribute();

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is not (ViewResult or PartialViewResult))
        {
            await next();
            return;
        }
        var response = context.HttpContext.Response;
        var body = response.Body;
        var ct = context.HttpContext.RequestAborted;
        using var buffer = new MemoryStream();
        try
        {
            response.Body = buffer;
            var executed = await next();
            if (executed.Exception != null || executed.Canceled) return;
        }
        finally { response.Body = body; }

        buffer.Position = 0;
        using var reader = new StreamReader(buffer);
        var html = await reader.ReadToEndAsync(ct);
        var images = new Dictionary<string, MediaReference>();
        foreach (Match match in ImageAttribute().Matches(html))
        {
            var groups = match.Groups;
            if (groups[7].Success)
                images.TryAdd(groups[2].Value, groups[7].Value == "bola" ? MediaReference.GoldenBall : MediaReference.GoldenGlove);
            else if (Guid.TryParse(groups[4].Value, out var id))
                images.TryAdd(groups[2].Value, new(groups[3].Value, id,
                    Guid.TryParse(groups[5].Value, out var edition) ? edition : null, groups[6].Success));
        }
        var links = new Dictionary<string, string>();
        try
        {
            foreach (var batch in images.Chunk(256))
            {
                var urls = await api.MediaLinksAsync(batch.Select(x => x.Value).ToArray(), ct);
                for (var i = 0; i < batch.Length; i++)
                    if (urls[i] is { } url) links.Add(batch[i].Key, HtmlEncoder.Default.Encode(url));
            }
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidDataException ||
            error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(error, "Links do R2 indisponíveis; mantidas as rotas de mídia do portal.");
        }
        if (links.Count > 0)
        {
            if (!response.Headers.ContainsKey("Cache-Control")) response.Headers.CacheControl = "private, no-cache";
            html = ImageAttribute().Replace(html, match => {
                var path = match.Groups[2].Value;
                if (!links.TryGetValue(path, out var url)) return match.Value;
                var attribute = match.Groups[1].Value;
                var original = match.Groups[7].Success ? path : $"{path}{(path.Contains('?') ? "&amp;" : "?")}original=true";
                var retry = attribute == "src" ? $" data-media-original=\"{original}\"" : "";
                return $"{attribute}=\"{url}\"{retry}";
            });
        }
        await response.WriteAsync(html, ct);
    }
}
