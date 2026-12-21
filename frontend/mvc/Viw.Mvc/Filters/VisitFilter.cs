using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Viw.Contracts.Admin;

namespace Viw.Mvc.Filters;

public sealed class VisitFilter(IHttpClientFactory clients, IConfiguration config, ILogger<VisitFilter> logger) : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        var http = context.HttpContext;
        var request = http.Request;
        if (context.Result is ViewResult && HttpMethods.IsGet(request.Method) && http.Response.StatusCode == 200
            && request.Path.Value is { Length: <= 400 } path && !request.Headers.ContainsKey("Purpose"))
        {
            if (!Guid.TryParseExact(request.Cookies["Viw.Visit"], "N", out var id) || id == Guid.Empty)
                id = Guid.NewGuid();
            http.Response.Cookies.Append("Viw.Visit", id.ToString("N"), new CookieOptions {
                HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = request.IsHttps || request.Headers.ContainsKey("CF-Ray"),
                MaxAge = TimeSpan.FromMinutes(30)
            });
            var visit = new PortalVisit(id, path, PortalVisit.Describe(request.Headers.UserAgent.ToString()),
                PortalVisit.Place(request.Headers["CF-IPCity"].ToString(), request.Headers["CF-IPCountry"].ToString()));
            http.Response.OnCompleted(async () => {
                if (http.Response.StatusCode != 200) return;
                using var client = clients.CreateClient("visits");
                client.DefaultRequestHeaders.Add("X-Viw-Visits", config["Visits:Key"]);
                try {
                    using var response = await client.PostAsJsonAsync("internal/visits", visit);
                    response.EnsureSuccessStatusCode();
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) {
                    logger.LogWarning(ex, "Falha ao registrar visita do portal.");
                }
            });
        }
        await next();
    }
}
