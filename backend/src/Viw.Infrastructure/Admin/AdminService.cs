using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Viw.Application.Admin;
using Viw.Contracts.Admin;
using Viw.Domain.Common;
using Viw.Domain.Competition;
using Viw.Infrastructure.Persistence;
using Viw.Infrastructure.Queries;
namespace Viw.Infrastructure.Admin;

public sealed partial class AdminService(ViwDbContext db) : IAdminService
{
    private const int Size = 30;
    public Task<Dictionary<string, string>> PlayerNamesAsync(string[] slugs, CancellationToken ct) =>
        db.PlayerRecords.Where(p => slugs.Contains(p.Slug))
            .Select(p => new { p.Slug, p.DisplayName })
            .ToDictionaryAsync(p => p.Slug, p => p.DisplayName, StringComparer.OrdinalIgnoreCase, ct);

    private static string Version(Entity entity) => Convert.ToBase64String(entity.RowVersion);
    private static void CheckVersion(Entity entity, string? expected)
    {
        if (string.IsNullOrWhiteSpace(expected) || Version(entity) != expected)
            throw new AdminRuleException("O registro foi alterado. Recarregue antes de salvar.", 409);
    }
    private void Audit(Entity entity, object? before, string actor, string reason, object? after = null)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5 || reason.Length > 200)
            throw new AdminRuleException("Informe um motivo entre 5 e 200 caracteres.");
        db.AuditEntryRecords.Add(new AuditEntry
        {
            EntityType = entity.GetType().Name,
            EntityId = entity.Id,
            Actor = actor,
            Reason = reason.Trim(),
            OccurredAt = DateTimeOffset.UtcNow,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before),
            AfterJson = JsonSerializer.Serialize(after ?? entity)
        });
    }
    private static PersonRow Person(Player p) => new(p.Id, p.DisplayName, p.Slug, p.OfficialImageId, Version(p));
    private static PersonRow Person(Coach p) => new(p.Id, p.DisplayName, p.Slug, p.OfficialImageId, Version(p));
    public async Task<AdminPage<PersonRow>> PeopleAsync(bool coaches, string? search, int page, CancellationToken ct, Guid? editionId = null)
    {
        if (coaches)
        {
            var q = db.CoachRecords.AsNoTracking().Where(x => search == null || x.DisplayName.Contains(search));
            var total = await q.CountAsync(ct); var rows = await q.OrderBy(x => x.DisplayName).ThenBy(x => x.Id).Skip((page - 1) * Size).Take(Size).ToListAsync(ct);
            return new(rows.Select(Person).ToArray(), page, total);
        }
        var query = db.PlayerRecords.AsNoTracking();
        if (editionId is { } edition)
            query = query.Where(player => (from link in db.PlayerIdentityLinkRecords
                                           join source in db.SourcePlayerRecords on link.SourcePlayerId equals source.Id
                                           where link.PlayerId == player.Id && link.UnlinkedAt == null && source.EditionId == edition
                                           select link.Id).Any());
        int count;
        List<Player> list;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var matches = await PlayerNameSearch.FindPlayersAsync(db, query, search, ct);
            count = matches.Length;
            var pageIds = matches.Skip((page - 1) * Size).Take(Size).Select(x => x.Id).ToArray();
            if (pageIds.Length == 0) return new([], page, count);
            list = await query.Where(x => pageIds.Contains(x.Id)).ToListAsync(ct);
            list = list.OrderBy(x => Array.IndexOf(pageIds, x.Id)).ToList();
        }
        else
        {
            count = await query.CountAsync(ct);
            list = await query.OrderBy(x => x.DisplayName).ThenBy(x => x.Id).Skip((page - 1) * Size).Take(Size).ToListAsync(ct);
        }
        var ids = list.Select(x => x.Id).ToArray();
        var memberships = await (from link in db.PlayerIdentityLinkRecords.AsNoTracking()
                                 join source in db.SourcePlayerRecords.AsNoTracking() on link.SourcePlayerId equals source.Id
                                 join cup in db.ChampionshipEditionRecords.AsNoTracking() on source.EditionId equals cup.Id
                                 where ids.Contains(link.PlayerId) && link.UnlinkedAt == null
                                 orderby cup.Year descending, cup.Semester descending
                                 select new { link.PlayerId, cup.Name, cup.Year, cup.Semester }).ToArrayAsync(ct);
        return new(list.Select(p => Person(p) with
        {
            Championships = memberships.Where(x => x.PlayerId == p.Id)
            .Select(x => $"{x.Name} · {x.Year}/{x.Semester}").Distinct().ToArray()
        }).ToArray(), page, count);
    }
    public async Task<PersonRow> UpdatePersonAsync(bool coach, Guid id, PersonCommand c, string actor, CancellationToken ct)
    {
        if (c.Name.Trim().Length < 2) throw new AdminRuleException("Informe o nome oficial com ao menos dois caracteres.");
        if (c.ImageId is { } image && !await db.MediaAssetRecords.AnyAsync(x => x.Id == image && x.IsPublic, ct))
            throw new AdminRuleException("Imagem pública cadastrada não encontrada.");
        if (coach)
        {
            if (c.SourceIds != null) throw new AdminRuleException("Vínculos de jogadores não se aplicam a técnicos.");
            var row = await db.CoachRecords.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new AdminRuleException("Técnico não encontrado.", 404);
            CheckVersion(row, c.Version); var before = Person(row);
            if (await db.CoachRecords.AnyAsync(x => x.Slug == c.Slug && x.Id != id, ct)) throw new AdminRuleException("Slug já utilizado.", 409);
            row.DisplayName = c.Name.Trim(); row.Slug = c.Slug; row.OfficialImageId = c.ImageId; Audit(row, before, actor, c.Reason, Person(row)); await db.SaveChangesAsync(ct); return Person(row);
        }
        if (c.SourceIds is { } ids)
            return await SaveIdentityCoreAsync(id, new IdentityCommand { Name = c.Name, SourceIds = ids, Version = c.Version }, actor, ct, c);
        var player = await db.PlayerRecords.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new AdminRuleException("Jogador não encontrado.", 404);
        CheckVersion(player, c.Version); var old = Person(player);
        if (await db.PlayerRecords.AnyAsync(x => x.Slug == c.Slug && x.Id != id, ct)) throw new AdminRuleException("Slug já utilizado.", 409);
        player.DisplayName = c.Name.Trim(); player.Slug = c.Slug; player.OfficialImageId = c.ImageId; Audit(player, old, actor, c.Reason, Person(player)); await db.SaveChangesAsync(ct); return Person(player);
    }
    public async Task<PersonRow> CreateCoachAsync(CoachCommand c, string actor, CancellationToken ct)
    {
        if (c.Name.Trim().Length < 2) throw new AdminRuleException("Informe o nome do técnico.");
        if (await db.CoachRecords.AnyAsync(x => x.Slug == c.Slug, ct)) throw new AdminRuleException("Slug já utilizado.", 409);
        var row = new Coach { DisplayName = c.Name.Trim(), Slug = c.Slug }; db.CoachRecords.Add(row); Audit(row, null, actor, c.Reason, Person(row)); await db.SaveChangesAsync(ct); return Person(row);
    }
    public async Task<AdminPage<SourceRow>> SourcesAsync(Guid? editionId, string? search, int page, CancellationToken ct, Guid? teamId = null, bool goalkeepers = false, bool unlinkedOnly = false, Guid? matchId = null)
    {
        var q = db.SourcePlayerRecords.AsNoTracking().Where(x => (editionId == null || x.EditionId == editionId) &&
            (!goalkeepers || x.AssignedPosition == "Goleiro"));
        if (teamId != null) q = q.Where(x => db.PlayerRegistrationRecords.Any(y => y.SourcePlayerId == x.Id && y.TeamEntryId == teamId));
        if (matchId != null)
        {
            var match = await db.MatchRecords.AsNoTracking().SingleOrDefaultAsync(x => x.Id == matchId && (editionId == null || x.EditionId == editionId), ct)
                ?? throw new AdminRuleException("Partida não encontrada na edição selecionada.", 404);
            q = q.Where(x => x.EditionId == match.EditionId && db.PlayerRegistrationRecords.Any(y => y.SourcePlayerId == x.Id &&
                (y.TeamEntryId == match.HomeTeamId || y.TeamEntryId == match.AwayTeamId)));
        }
        if (unlinkedOnly) q = q.Where(x => !db.PlayerIdentityLinkRecords.Any(l => l.SourcePlayerId == x.Id && l.UnlinkedAt == null));
        int total;
        SourcePlayer[] rows;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var names = await q.Select(x => new PlayerNameSearch.Candidate(x.Id, x.OriginalName, null, x.Nickname)).ToArrayAsync(ct);
            var matches = PlayerNameSearch.Rank(names, search, ct);
            total = matches.Length;
            var pageIds = matches.Skip((page - 1) * Size).Take(Size).Select(x => x.Id).ToArray();
            if (pageIds.Length == 0) return new([], page, total);
            rows = await q.Where(x => pageIds.Contains(x.Id)).ToArrayAsync(ct);
            rows = rows.OrderBy(x => Array.IndexOf(pageIds, x.Id)).ToArray();
        }
        else
        {
            total = await q.CountAsync(ct);
            rows = await q.OrderBy(x => x.OriginalName).ThenBy(x => x.Id).Skip((page - 1) * Size).Take(Size).ToArrayAsync(ct);
        }
        return new(await SourceRows(rows, ct), page, total);
    }
    private async Task<SourceRow[]> SourceRows(SourcePlayer[] rows, CancellationToken ct)
    {
        var ids = rows.Select(x => x.Id).ToArray();
        var links = await (from l in db.PlayerIdentityLinkRecords
                           join p in db.PlayerRecords on l.PlayerId equals p.Id
                           where ids.Contains(l.SourcePlayerId) && l.UnlinkedAt == null
                           select new { l.SourcePlayerId, l.Id, l.PlayerId, p.DisplayName }).ToArrayAsync(ct);
        var teams = await (from registration in db.PlayerRegistrationRecords.AsNoTracking()
                           join team in db.TeamEntryRecords.AsNoTracking() on registration.TeamEntryId equals team.Id
                           where ids.Contains(registration.SourcePlayerId)
                           select new { registration.SourcePlayerId, team.Id, team.Name }).Distinct().OrderBy(x => x.Name).ToArrayAsync(ct);
        return rows.Select(x =>
        {
            var l = links.SingleOrDefault(y => y.SourcePlayerId == x.Id); return new SourceRow(x.Id, x.EditionId, x.OriginalName, l?.PlayerId, l?.DisplayName, l?.Id, x.AssignedPosition, Version(x),
            teams.Where(t => t.SourcePlayerId == x.Id).Select(t => new SourceTeamRow(t.Id, t.Name)).ToArray());
        }).ToArray();
    }
    public async Task<AdminPage<AuditRow>> AuditAsync(int page, CancellationToken ct)
    {
        var q = db.AuditEntryRecords.AsNoTracking(); return new(await q.OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id).Skip((page - 1) * Size).Take(Size)
            .Select(x => new AuditRow(x.Id, x.EntityType, x.EntityId, x.Actor, x.Reason, x.BeforeJson, x.AfterJson, x.OccurredAt)).ToArrayAsync(ct), page, await q.CountAsync(ct));
    }
}
