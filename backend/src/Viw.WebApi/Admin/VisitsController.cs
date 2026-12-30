using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Viw.Application.Admin;
using Viw.Contracts.Admin;

namespace Viw.WebApi.Admin;

/// <summary>Rota Angular sem parâmetros.</summary>
public sealed record AdminScreen([Required, RegularExpression(@"^/[a-z-]{1,40}$")] string Path);

/// <summary>Coleta de visualizações e relatório restrito a administradores.</summary>
[ApiController, Route("api/admin/visits")]
public sealed class VisitsController(AdminIdentityDbContext db, IConfiguration config, VisitRecorder visits) : ControllerBase
{
    /// <summary>Ingestão exclusiva do servidor MVC.</summary>
    [HttpPost("/internal/visits"), ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> Portal(PortalVisit visit, CancellationToken ct)
    {
        if (!IsPortalRequest(config, Request)) return Unauthorized();
        if (visit.Visitor == Guid.Empty || !visit.Path.StartsWith('/') || visit.Path.IndexOfAny(['?', '#']) >= 0)
            return BadRequest();
        if (visit.SearchTerm?.Any(char.IsControl) == true)
            return Problem(statusCode: StatusCodes.Status400BadRequest, detail: "O termo de busca contém caracteres de controle.");
        var term = visit.SearchTerm?.Trim();
        db.Visits.Add(new Visit {
            Event = "Portal", Path = visit.Path, Visitor = visit.Visitor,
            Device = visit.Device, Location = visit.Location,
            SearchTerm = string.IsNullOrEmpty(term) ? null : term.ToLowerInvariant()
        });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    internal static bool IsPortalRequest(IConfiguration config, HttpRequest request) =>
        config["Visits:Key"] is { Length: >= 32 } key && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(request.Headers["X-Viw-Visits"].ToString()));

    /// <summary>Registra uma tela aberta pela conta autenticada.</summary>
    [HttpPost, Authorize(Policy = AdminSetup.EditorPolicy), ValidateAntiForgeryToken]
    public async Task<IActionResult> Screen(AdminScreen screen)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return Unauthorized();
        await visits.RecordAsync(HttpContext, "Admin", "/admin" + screen.Path, id);
        return NoContent();
    }

    /// <summary>
    /// Atividade dos últimos dias de Brasília ou, se <paramref name="minutes"/> for informado, dos últimos minutos.
    /// Até 500 eventos recentes.
    /// </summary>
    [HttpGet, Authorize(Policy = AdminSetup.OwnerPolicy)]
    public async Task<IActionResult> Report([FromServices] IAdminService admin, [Range(1, 30)] int days = 7,
        [Range(30, 1440)] int? minutes = null, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var start = minutes is { } span ? now.AddMinutes(-span) : now.AddHours(-3).Date.AddDays(1 - days).AddHours(3);
        var events = db.Visits.AsNoTracking().Where(v => v.AtUtc >= start);
        var views = events.Where(v => v.Event == "Portal" || v.Event == "Admin");
        var active = await db.Visits.Where(v => v.AtUtc >= now.AddMinutes(-5) && v.Event != "Login recusado")
            .Select(v => v.Visitor).Distinct().CountAsync(ct);
        var daily = await views.GroupBy(v => v.AtUtc.AddHours(-3).Date)
            .Select(g => new { Day = g.Key, Views = g.Count(), Sessions = g.Select(v => v.Visitor).Distinct().Count() })
            .OrderByDescending(d => d.Day).ToListAsync(ct);
        var logins = await events.Where(v => v.Event == "Login" || v.Event == "Login recusado")
            .GroupBy(v => v.Event).Select(g => new { Action = g.Key, Count = g.Count() }).ToListAsync(ct);
        var portal = views.Where(v => v.Event == "Portal");
        var searches = await portal.Where(v => v.SearchTerm != null).GroupBy(v => v.SearchTerm)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).ThenBy(x => x.Name).Take(50).ToListAsync(ct);
        var pages = await portal.GroupBy(v => v.Path).Select(g => new { Name = g.Key, Views = g.Count() })
            .OrderByDescending(x => x.Views).ThenBy(x => x.Name).ToListAsync(ct);
        const string cupPrefix = "/campeonatos/";
        const string playerPrefix = "/wiki/jogadores/";
        var cups = await portal.Where(v => v.Path.StartsWith(cupPrefix) && v.Path.Length > cupPrefix.Length)
            .Select(v => v.Path.Substring(cupPrefix.Length))
            .GroupBy(path => path.Substring(0, (path + "/").IndexOf("/")))
            .Select(g => new { Name = g.Key, Views = g.Count() })
            .OrderByDescending(x => x.Views).ThenBy(x => x.Name).ToListAsync(ct);
        var playerViews = await portal.Where(v => v.Path.StartsWith(playerPrefix) && v.Path.Length > playerPrefix.Length)
            .GroupBy(v => v.Path.Substring(playerPrefix.Length))
            .Select(g => new { Slug = g.Key, Views = g.Count() }).OrderByDescending(x => x.Views).ThenBy(x => x.Slug)
            .ToListAsync(ct);
        var recent = await (from v in events
            join u in db.Users on v.UserId equals u.Id into accounts
            from u in accounts.DefaultIfEmpty()
            orderby v.AtUtc descending, v.Id descending
            select new { v.Id, v.AtUtc, v.Event, v.Path, v.Device, v.Location, Account = u.Email, v.Visitor })
            .Take(500).ToListAsync(ct);
        string? PlayerSlug(string evt, string path) =>
            evt == "Portal" && path.StartsWith(playerPrefix) && path.Length > playerPrefix.Length ? path[playerPrefix.Length..] : null;
        var names = await admin.PlayerNamesAsync(playerViews.Select(x => x.Slug)
            .Concat(recent.Select(v => PlayerSlug(v.Event, v.Path)).OfType<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), ct);
        var players = playerViews.Select(x => new {
            x.Slug, Name = names.GetValueOrDefault(x.Slug, "Perfil indisponível"), x.Views
        });
        var ids = recent.Select(v => v.Visitor).Distinct().ToArray();
        var periods = await events.Where(v => ids.Contains(v.Visitor)).GroupBy(v => v.Visitor)
            .Select(g => new { Visitor = g.Key, First = g.Min(v => v.AtUtc), Last = g.Max(v => v.AtUtc) })
            .ToDictionaryAsync(x => x.Visitor, ct);
        return Ok(new {
            portalBaseUrl = config["Site:PublicBaseUrl"]?.TrimEnd('/'),
            active, daily, cups, players, pages, searches, views = daily.Sum(x => x.Views),
            sessions = await views.Select(v => v.Visitor).Distinct().CountAsync(ct),
            successful = logins.FirstOrDefault(x => x.Action == "Login")?.Count ?? 0,
            failed = logins.FirstOrDefault(x => x.Action == "Login recusado")?.Count ?? 0,
            recent = recent.Select(v => new {
                v.Id, At = DateTime.SpecifyKind(v.AtUtc, DateTimeKind.Utc), v.Event, v.Path, v.Device, v.Location,
                v.Account, Session = v.Visitor.ToString("N")[..8],
                PlayerName = PlayerSlug(v.Event, v.Path) is { } slug ? names.GetValueOrDefault(slug, "Perfil indisponível") : null,
                First = DateTime.SpecifyKind(periods[v.Visitor].First, DateTimeKind.Utc),
                Last = DateTime.SpecifyKind(periods[v.Visitor].Last, DateTimeKind.Utc)
            })
        });
    }
}
