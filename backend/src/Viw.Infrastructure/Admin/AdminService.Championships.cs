using System.Data;
using Microsoft.EntityFrameworkCore;
using Viw.Application.Admin;
using Viw.Contracts.Admin;
using Viw.Domain.Competition;
using Viw.Domain.Competition.Enum;
using Viw.Infrastructure.Queries;

namespace Viw.Infrastructure.Admin;

public sealed partial class AdminService
{
    public async Task<EditionClosureRow> EditionClosureAsync(Guid id, CancellationToken ct)
    {
        var edition = await db.ChampionshipEditionRecords.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new AdminRuleException("Campeonato não encontrado.", 404);
        return await PreviewClosureAsync(edition, ct);
    }

    public async Task<EditionClosureRow> CloseEditionAsync(Guid id, CloseEditionCommand command, string actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var edition = await db.ChampionshipEditionRecords.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new AdminRuleException("Campeonato não encontrado.", 404);
        CheckVersion(edition, command.Version);
        var preview = await PreviewClosureAsync(edition, ct);
        if (preview.BlockedReason != null) throw new AdminRuleException(preview.BlockedReason);
        // A classificação pode mudar sem alterar a RowVersion da edição.
        if (preview.ChampionId != command.ChampionId)
            throw new AdminRuleException("O resultado mudou. Consulte novamente a classificação.", 409);

        edition.Status = EditionStatus.Archived;
        Audit(edition, new { preview.Status }, actor, command.Reason,
            new { Status = edition.Status.ToString(), preview.ChampionId, preview.ChampionName });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return preview with { Status = edition.Status.ToString(), Version = Version(edition), BlockedReason = "Campeonato já encerrado." };
    }

    private async Task<EditionClosureRow> PreviewClosureAsync(ChampionshipEdition edition, CancellationToken ct)
    {
        var games = await db.MatchRecords.AsNoTracking().Where(x => x.EditionId == edition.Id)
            .Select(x => x.Status).ToArrayAsync(ct);
        var finished = games.Count(x => x == MatchStatus.Finished);
        var pending = games.Count(x => x is not (MatchStatus.Finished or MatchStatus.Cancelled));
        var view = await new ViwQueries(db).CompetitionViewAsync(edition, true, ct);
        var leaders = view.Overall.Where(x => x.Position == 1).ToArray();
        var champion = leaders.Length == 1 ? leaders[0].Team : null;
        if (champion != null && edition.Status == EditionStatus.Active)
        {
            var official = await db.TeamEntryRecords.AnyAsync(x => x.Id == champion.Id && x.SourceResultOrder != null, ct);
            var finals = view.Phases.SelectMany(p => p.Matches.Where(m => CompetitionCampaign.IsFinal(m.Title)
                || p.Matches.Count == 1 && CompetitionCampaign.IsFinal(p.Phase.Name))).ToArray();
            // A melhor campanha acumulada não substitui uma decisão ausente.
            if (!official && !(finals.Length == 1 && (finals[0].Home?.Id == champion.Id || finals[0].Away?.Id == champion.Id))
                && !(view.Phases.Count == 1 && finals.Length == 0))
                champion = null;
        }
        var blocked = edition.Status switch
        {
            EditionStatus.Archived => "Campeonato já encerrado.",
            not EditionStatus.Active => "Somente campeonatos em andamento podem ser encerrados.",
            _ when pending > 0 => "Há partidas pendentes. Confira os resultados no Copa Fácil.",
            _ when finished == 0 => "Nenhuma partida encerrada.",
            _ when champion == null => "Não há campeão único confirmado pela classificação ou pela final.",
            _ => null
        };
        return new(edition.Status.ToString(), Version(edition), finished, pending,
            pending == 0 && finished > 0 ? champion?.Id : null, pending == 0 && finished > 0 ? champion?.Name : null, blocked);
    }
}
