using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Infrastructure.Persistence;

namespace Viw.Infrastructure.Queries;

public sealed record MediaLocation(string? Key, string? ContentType, string? Source);

public sealed class MediaCatalog(ViwDbContext db)
{
    public async Task<Dictionary<MediaReference, MediaLocation>> ResolveAsync(MediaReference[] references, CancellationToken ct)
    {
        Guid[] Ids(string kind) => references.Where(x => x.Kind == kind).Select(x => x.Id).Distinct().ToArray();
        var selected = new Dictionary<MediaReference, (Guid? Asset, string? Source)>();
        var players = Ids("players");
        if (players.Length > 0)
        {
            var official = await db.PlayerRecords.Where(x => players.Contains(x.Id) && x.OfficialImageId != null)
                .Select(x => new { x.Id, x.OfficialImageId }).ToDictionaryAsync(x => x.Id, x => x.OfficialImageId, ct);
            var photos = await (from link in db.PlayerIdentityLinkRecords
                join player in db.SourcePlayerRecords on link.SourcePlayerId equals player.Id
                join edition in db.ChampionshipEditionRecords on player.EditionId equals edition.Id
                where players.Contains(link.PlayerId) && link.UnlinkedAt == null &&
                    (player.SourceImageAssetId != null || player.SourceImageUrl != null)
                orderby edition.Year descending, edition.Semester descending, player.Id
                select new { link.PlayerId, player.EditionId, player.SourceImageAssetId, player.SourceImageUrl }).ToListAsync(ct);
            var byPlayer = photos.ToLookup(x => x.PlayerId);
            foreach (var item in references.Where(x => x.Kind == "players"))
            {
                var photo = byPlayer[item.Id].FirstOrDefault(x => item.EditionId == null || item.EditionId == x.EditionId);
                var preferred = item.EditionId == null ? official.GetValueOrDefault(item.Id) : null;
                selected[item] = (preferred ?? photo?.SourceImageAssetId, photo?.SourceImageUrl);
            }
        }
        var sources = Ids("sourceplayers");
        if (sources.Length > 0)
            foreach (var row in await db.SourcePlayerRecords.Where(x => sources.Contains(x.Id))
                .Select(x => new { x.Id, x.SourceImageAssetId, x.SourceImageUrl }).ToListAsync(ct))
                selected[new("sourceplayers", row.Id)] = (row.SourceImageAssetId, row.SourceImageUrl);
        var teams = Ids("teams");
        if (teams.Length > 0)
            foreach (var row in await db.TeamEntryRecords.Where(x => teams.Contains(x.Id))
                .Select(x => new { x.Id, Asset = x.OfficialImageId ?? x.SourceImageAssetId, x.SourceImageUrl }).ToListAsync(ct))
                selected[new("teams", row.Id)] = (row.Asset, row.SourceImageUrl);
        var editions = Ids("editions");
        if (editions.Length > 0)
            foreach (var row in await db.ChampionshipEditionRecords.Where(x => editions.Contains(x.Id))
                .Select(x => new { x.Id, x.SourceImageAssetId, x.SourceImageUrl, x.SourceCoverAssetId, x.SourceCoverUrl }).ToListAsync(ct))
            {
                selected[new("editions", row.Id)] = (row.SourceImageAssetId, row.SourceImageUrl);
                selected[new("editions", row.Id, Cover: true)] = (row.SourceCoverAssetId, row.SourceCoverUrl);
            }
        var ids = selected.Values.Select(x => x.Asset).OfType<Guid>().Distinct().ToArray();
        var assets = await db.MediaAssetRecords.Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.StorageKey, x.ContentType }).ToDictionaryAsync(x => x.Id, ct);
        var result = new Dictionary<MediaReference, MediaLocation>();
        foreach (var item in references)
        {
            var key = new MediaReference(item.Kind, item.Id, item.Kind == "players" ? item.EditionId : null,
                item.Kind == "editions" && item.Cover);
            if (!selected.TryGetValue(key, out var photo)) continue;
            var asset = photo.Asset is { } id ? assets.GetValueOrDefault(id) : null;
            result[item] = new(asset?.StorageKey, asset?.ContentType, photo.Source);
        }
        return result;
    }
}
