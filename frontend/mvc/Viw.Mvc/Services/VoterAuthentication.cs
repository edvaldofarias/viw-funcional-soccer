using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Viw.Mvc.Services;

public static class VoterAuthentication
{
    public static bool IsConfigured(IConfiguration config) =>
        !string.IsNullOrWhiteSpace(config["Google:ClientId"]) && !string.IsNullOrWhiteSpace(config["Google:ClientSecret"]);

    public static void AddVoterAuthentication(this WebApplicationBuilder builder)
    {
        var auth = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options => {
                options.Cookie.Name = "Viw.Wiki.Session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromHours(12);
                options.SlidingExpiration = false;
            });
        var config = builder.Configuration;
        if (!IsConfigured(config)) return;
        auth.AddGoogle(options => {
            options.ClientId = config["Google:ClientId"]!;
            options.ClientSecret = config["Google:ClientSecret"]!;
            options.Scope.Clear();
            options.Scope.Add("profile");
            options.UsePkce = true;
            options.SaveTokens = false;
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            if (builder.Environment.IsDevelopment()) options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.Events.OnCreatingTicket = context => {
                var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrWhiteSpace(id)) throw new InvalidDataException("Identificador do Google ausente.");
                var voter = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("viw:google:" + id)));
                context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, voter)], CookieAuthenticationDefaults.AuthenticationScheme));
                return Task.CompletedTask;
            };
            options.Events.OnRemoteFailure = context => {
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("Viw.Wiki").LogWarning("Login Google não concluído. Rastreio {TraceId}.", context.HttpContext.TraceIdentifier);
                context.HandleResponse();
                context.Response.Redirect("/conta/google/falha");
                return Task.CompletedTask;
            };
        });
    }
}
