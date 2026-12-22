using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Catalog;
using Viw.Domain.Competition;
using Viw.Infrastructure.Persistence;
using Viw.WebApi.Admin;

namespace Viw.WebApi.Controllers;

/// <summary>Avaliações da Wiki acessíveis somente pelo servidor MVC.</summary>
[ApiController, Route("internal/players/{id:guid}/ratings"), ApiExplorerSettings(IgnoreApi = true)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlayerRatingsController(ViwDbContext db, IConfiguration config) : ControllerBase
{
    private const string VoterHeader = "X-Viw-Voter";

    /// <summary>Retorna as médias e, se disponível, a avaliação da conta atual.</summary>
    [HttpGet]
    public async Task<ActionResult<RatingSummary>> Get(Guid id, CancellationToken ct)
    {
        if (!VisitsController.IsPortalRequest(config, Request)) return Unauthorized();
        var voter = Request.Headers[VoterHeader].ToString();
        if (Request.Headers.ContainsKey(VoterHeader) && !ValidVoter(voter)) return BadRequest();

        var summary = await db.PlayerRatingRecords.Where(r => r.PlayerId == id)
            .GroupBy(r => r.PlayerId)
            .Select(g => new RatingSummary(g.Count(), g.Average(r => r.Group), g.Average(r => r.Skill),
                g.Average(r => r.Pressure), g.Average(r => r.Effort), g.Average(r => r.FairPlay), g.Average(r => r.Vision),
                g.Where(r => voter != "" && r.Voter == voter)
                    .Select(r => new PlayerScores(r.Group, r.Skill, r.Pressure, r.Effort, r.FairPlay, r.Vision))
                    .FirstOrDefault()))
            .SingleOrDefaultAsync(ct);
        if (summary is not null) return summary;
        if (!await db.PlayerRecords.AnyAsync(p => p.Id == id, ct)) return NotFound();
        return new RatingSummary(0, 0, 0, 0, 0, 0, 0, null);
    }

    /// <summary>Cria ou substitui a avaliação da conta atual.</summary>
    [HttpPut]
    public async Task<IActionResult> Put(Guid id, PlayerScores scores, CancellationToken ct)
    {
        if (!VisitsController.IsPortalRequest(config, Request)) return Unauthorized();
        var voter = Request.Headers[VoterHeader].ToString();
        if (!ValidVoter(voter)) return BadRequest();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serializa os votos e a exclusão do mesmo jogador, inclusive antes do primeiro voto.
        if (!await db.PlayerRecords.FromSql($"SELECT * FROM [viw].[Player] WITH (XLOCK) WHERE [Id] = {id}").AnyAsync(ct))
            return NotFound();
        var rating = await db.PlayerRatingRecords.SingleOrDefaultAsync(r => r.PlayerId == id && r.Voter == voter, ct);
        if (rating is null)
        {
            rating = new PlayerRating { PlayerId = id, Voter = voter };
            db.PlayerRatingRecords.Add(rating);
        }
        rating.Group = scores.Group;
        rating.Skill = scores.Skill;
        rating.Pressure = scores.Pressure;
        rating.Effort = scores.Effort;
        rating.FairPlay = scores.FairPlay;
        rating.Vision = scores.Vision;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    private static bool ValidVoter(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitUpper);
}
