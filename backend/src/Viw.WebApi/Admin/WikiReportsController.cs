using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Viw.Application.Queries;
using Viw.Contracts.Catalog;

namespace Viw.WebApi.Admin;

/// <summary>Decisão editorial com justificativa.</summary>
public sealed record FinishWikiReport([Required] string Status, [Required, StringLength(3000)] string Resolution);

/// <summary>Fila compartilhada de correções da Wiki.</summary>
[ApiController, Route("api/admin/wiki-reports"), Authorize(Policy = AdminSetup.EditorPolicy), AutoValidateAntiforgeryToken]
public sealed class WikiReportsController(AdminIdentityDbContext db, IConfiguration config) : ControllerBase
{
    /// <summary>Recebe um relato somente do servidor MVC.</summary>
    [HttpPost("/internal/wiki-reports/{playerId:guid}"), AllowAnonymous, IgnoreAntiforgeryToken, ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> Submit(Guid playerId, WikiReportRequest input,
        [FromServices] IViwQueries queries, CancellationToken ct)
    {
        if (!VisitsController.IsPortalRequest(config, Request)) return Unauthorized();
        if (!WikiReportRequest.Categories.Contains(input.Category)) return BadRequest();
        var player = await queries.PlayerByIdAsync(playerId, ct);
        if (player is null) return NotFound();
        db.WikiReports.Add(new WikiReport {
            PlayerId = player.Id, PlayerName = player.Name, Slug = player.Slug,
            Category = input.Category, Edition = input.Edition?.Trim(), MissingTeams = input.MissingTeams?.Trim(),
            IncorrectTeams = input.IncorrectTeams?.Trim(), RelatedPlayer = input.RelatedPlayer?.Trim(),
            Details = input.Details.Trim(), Evidence = input.Evidence?.Trim()
        });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Quantidade de relatos ainda não abertos.</summary>
    [HttpGet("unread")]
    public async Task<IActionResult> Unread(CancellationToken ct) =>
        Ok(await db.WikiReports.CountAsync(r => r.Status == "Enviado", ct));

    /// <summary>Relatos mais recentes, com filtro opcional.</summary>
    [HttpGet]
    public async Task<IActionResult> List(string? status, [Range(1, 100000)] int page = 1, CancellationToken ct = default)
    {
        if (status is not (null or "Enviado" or "Lido" or "Resolvido" or "Fechado")) return BadRequest();
        const int pageSize = 20;
        var query = db.WikiReports.AsNoTracking();
        if (status != null) query = query.Where(r => r.Status == status);
        var totalCount = await query.CountAsync(ct);
        var items = await query.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var portalBaseUrl = config["Site:PublicBaseUrl"]?.TrimEnd('/');
        return Ok(new { items, totalCount, pageSize, portalBaseUrl });
    }

    /// <summary>A primeira abertura registra a leitura para toda a equipe.</summary>
    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        await db.WikiReports.Where(r => r.Id == id && r.Status == "Enviado")
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, "Lido").SetProperty(r => r.ReadAt, DateTime.UtcNow), ct);
        var report = await db.WikiReports.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        return report is null ? NotFound() : Ok(report);
    }

    /// <summary>Registra o resultado da revisão sem alterar o perfil.</summary>
    [HttpPost("{id:guid}/finish")]
    public async Task<IActionResult> Finish(Guid id, FinishWikiReport input, CancellationToken ct)
    {
        if (input.Status is not ("Resolvido" or "Fechado")) return BadRequest();
        var report = await db.WikiReports.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return NotFound();
        if (report.Status != "Lido") return Conflict();
        report.Status = input.Status;
        report.FinishedAt = DateTime.UtcNow;
        report.FinishedBy = User.Identity!.Name;
        report.Resolution = input.Resolution.Trim();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        return Ok(report);
    }
}
