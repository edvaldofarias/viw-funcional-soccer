using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Viw.Contracts.Admin;

namespace Viw.WebApi.Admin;

/// <summary>Registra atividade administrativa sem persistir dados de autenticação.</summary>
public sealed class VisitRecorder(AdminIdentityDbContext db, ILogger<VisitRecorder> logger)
{
    /// <summary>Relaciona a atividade ao navegador e, quando autenticado, à conta.</summary>
    public async Task RecordAsync(HttpContext http, string action, string path, Guid? userId)
    {
        var request = http.Request;
        if (!Guid.TryParseExact(request.Cookies["Viw.Visit"], "N", out var id) || id == Guid.Empty)
            id = Guid.NewGuid();
        http.Response.Cookies.Append("Viw.Visit", id.ToString("N"), new CookieOptions {
            HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = request.IsHttps || request.Headers.ContainsKey("CF-Ray"),
            MaxAge = TimeSpan.FromMinutes(30)
        });
        db.Visits.Add(new Visit {
            Visitor = id, Event = action, Path = path, UserId = userId,
            Device = PortalVisit.Describe(request.Headers.UserAgent.ToString()),
            Location = PortalVisit.Place(request.Headers["CF-IPCity"].ToString(), request.Headers["CF-IPCountry"].ToString())
        });
        try {
            await db.SaveChangesAsync(http.RequestAborted);
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or TimeoutException) {
            logger.LogWarning(ex, "Falha ao registrar evento do Admin: {Action}", action);
        }
    }
}

internal sealed class VisitRetention(IServiceScopeFactory scopes, ILogger<VisitRetention> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AdminIdentityDbContext>();
            var cutoff = DateTime.UtcNow.AddDays(-30);
            try {
                await db.Visits.Where(v => v.AtUtc < cutoff).ExecuteDeleteAsync(stoppingToken);
            }
            catch (DbException ex) {
                logger.LogError(ex, "Falha ao excluir visitas vencidas.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
