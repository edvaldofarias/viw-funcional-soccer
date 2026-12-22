using System.Data;
using Microsoft.EntityFrameworkCore;
using Viw.Application.Admin;
using Viw.Contracts.Admin;
using Viw.Domain.Competition;
using Viw.Domain.Competition.Enum;
using Viw.Infrastructure.Persistence;

namespace Viw.Infrastructure.Admin;

public sealed partial class AdminService
{
    public Task<byte[]?> SelectionPhotoAsync(Guid id, bool publishedOnly, CancellationToken ct) =>
        db.Set<SelectionPhoto>().Where(photo => photo.PhotoId == id && (!publishedOnly ||
            db.AwardGrantRecords.Any(grant => grant.EditionId == photo.EditionId && grant.Status == AwardStatus.Confirmed &&
                db.AwardDefinitionRecords.Any(d => d.Id == grant.AwardDefinitionId && d.Code == "selection-championship"))))
            .Select(x => x.Jpeg).SingleOrDefaultAsync(ct);

    public async Task SaveSelectionAsync(Guid editionId, SelectionCommand command, string actor, CancellationToken ct)
    {
        if (command.Status is not ("Draft" or "Confirmed" or "Revoked"))
            throw new AdminRuleException("Situação inválida.");
        var status = Enum.Parse<AwardStatus>(command.Status);
        if (command.Members.Any(x => x is null || string.IsNullOrWhiteSpace(x.Position) || x.Position.Length > 100))
            throw new AdminRuleException("Informe a posição de cada jogador.");
        var ids = command.Members.Select(x => x.SourcePlayerId).ToArray();
        if (status != AwardStatus.Revoked && ids.Length == 0)
            throw new AdminRuleException("Adicione pelo menos um jogador.");
        if (ids.Distinct().Count() != ids.Length)
            throw new AdminRuleException("Não repita jogadores na seleção.");
        var jpeg = command.Photo is null ? null : DecodePhoto(command.Photo);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var definition = await db.AwardDefinitionRecords.SingleAsync(x => x.Code == "selection-championship", ct);
        var active = await db.AwardGrantRecords.Where(x => x.EditionId == editionId &&
            x.AwardDefinitionId == definition.Id && x.Status != AwardStatus.Revoked).ToListAsync(ct);
        var previous = await db.Set<SelectionPhoto>().Where(x => x.EditionId == editionId)
            .Select(x => (Guid?)x.PhotoId).SingleOrDefaultAsync(ct);
        if (previous != command.PreviousPhotoId || active.Count != command.Versions.Count ||
            active.Any(x => command.Versions.GetValueOrDefault(x.Id) != Version(x)))
            throw new AdminRuleException("A seleção mudou. Recarregue antes de salvar.", 409);
        if (status == AwardStatus.Revoked && active.Count == 0)
            throw new AdminRuleException("Não há seleção para revogar.");
        if (await db.SourcePlayerRecords.CountAsync(x => x.EditionId == editionId && ids.Contains(x.Id), ct) != ids.Length)
            throw new AdminRuleException("Selecione somente jogadores desta edição.");

        var photoId = previous;
        if (command.RemovePhoto || status == AwardStatus.Revoked || jpeg is not null)
        {
            var photo = previous is null ? null : await db.Set<SelectionPhoto>().SingleAsync(x => x.EditionId == editionId, ct);
            photoId = null;
            if (jpeg is not null && status != AwardStatus.Revoked && !command.RemovePhoto)
            {
                photo ??= db.Add(new SelectionPhoto { EditionId = editionId }).Entity;
                photo.PhotoId = Guid.NewGuid();
                photo.Jpeg = jpeg;
                photoId = photo.PhotoId;
            }
            else if (photo is not null) db.Remove(photo);
        }

        var now = DateTimeOffset.UtcNow;
        void Apply(AwardGrant grant, SelectionMember? member)
        {
            var before = grant.SourcePlayerId is null ? null : Award(grant) with { SelectionPhotoId = previous };
            if (member is not null)
            {
                grant.SourcePlayerId = member.SourcePlayerId;
                grant.Position = member.Position.Trim();
            }
            grant.Status = member is null ? AwardStatus.Revoked : status;
            grant.ConfirmedAt = grant.Status == AwardStatus.Confirmed ? now : null;
            grant.DecidedBy = actor;
            Audit(grant, before, actor, "Seleção do campeonato revisada.", Award(grant) with { SelectionPhotoId = photoId });
        }

        if (status != AwardStatus.Revoked)
        {
            foreach (var member in command.Members)
            {
                var grant = active.FirstOrDefault(x => x.SourcePlayerId == member.SourcePlayerId && x.Position == member.Position.Trim())
                    ?? active.FirstOrDefault(x => x.SourcePlayerId == member.SourcePlayerId);
                if (grant is null)
                    grant = db.Add(new AwardGrant { EditionId = editionId, AwardDefinitionId = definition.Id }).Entity;
                else active.Remove(grant);
                Apply(grant, member);
            }
        }
        foreach (var removed in active) Apply(removed, null);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
