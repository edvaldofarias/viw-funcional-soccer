using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Viw.Application.Admin;
using Viw.Contracts.Admin;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Viw.Application.Queries;
using Viw.Contracts.Catalog;
using Viw.WebApi.Admin;

namespace Viw.IntegrationTests.Admin;

public sealed class AdminSecurityTests
{
    [Theory]
    [InlineData("https://admin.example.org", "/api/admin/session/login", true)]
    [InlineData("https://admin.example.org", "/api/v1/championships", true)]
    [InlineData("https://other.example.org", "/api/admin/session/login", false)]
    public async Task AdminCorsOnlyAllowsConfiguredOrigin(string origin, string path, bool allowed)
    {
        using var factory = Factory().WithWebHostBuilder(web => web.UseSetting("Admin:Origin", "https://admin.example.org"));
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://api.example.org") });
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", path.Contains("/admin/") ? "POST" : "GET");
        request.Headers.Add("Access-Control-Request-Headers", "content-type,x-viw-csrf");
        using var response = await client.SendAsync(request);
        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Credentials"));
        Assert.Equal(allowed ? origin : null, response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) ? values.Single() : null);
    }

    private static WebApplicationFactory<Program> Factory(Mock<IAdminService>? service=null,bool testAuthentication=false,string environment="Development")=>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web=>web.UseEnvironment(environment)
        .ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(new Dictionary<string,string?> { ["ConnectionStrings:ViwDatabase"]="",["Monitoring:ApiKey"]="test-monitor-key-for-tests-only-123456789" }))
        .ConfigureServices(s=>{
            if(service!=null){s.RemoveAll<IAdminService>();s.AddSingleton(service.Object);}
            if(testAuthentication){s.AddTransient<TestAdminHandler>();s.PostConfigure<AuthenticationOptions>(o=>o.SchemeMap[IdentityConstants.ApplicationScheme].HandlerType=typeof(TestAdminHandler));}
        }));

    [Theory]
    [InlineData("/api/admin/players")]
    [InlineData("/api/admin/raio-x")]
    [InlineData("/api/admin/home")]
    [InlineData("/api/admin/sources")]
    [InlineData("/api/admin/award-definitions")]
    [InlineData("/api/admin/audit")]
    [InlineData("/api/admin/championships/11111111-1111-1111-1111-111111111111/closure")]
    [InlineData("/api/admin/users")]
    [InlineData("/api/admin/visits")]
    [InlineData("/api/admin/wiki-reports")]
    [InlineData("/api/admin/wiki-reports/unread")]
    public async Task Anonymous_or_monitoring_key_cannot_access_admin(string path)
    {
        // Arrange
        using var factory=Factory();using var client=factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Viw-Monitor-Key","test-monitor-key-for-tests-only-123456789");
        // Act
        using var response=await client.GetAsync(path);
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.Location.ShouldBeNull();
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }
    [Theory]
    [InlineData("/api/admin/raio-x")]
    [InlineData("/api/admin/home")]
    [InlineData("/api/admin/users")]
    [InlineData("/api/admin/visits")]
    [InlineData("/api/admin/championships/11111111-1111-1111-1111-111111111111/closure")]
    public async Task Editor_cannot_access_administrator_screens(string path)
    {
        // Arrange
        using var factory=Factory(testAuthentication:true);using var client=factory.CreateClient();client.DefaultRequestHeaders.Add("X-Test-Role","Editor");
        // Act
        using var response=await client.GetAsync(path);
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
    [Fact]
    public async Task Raio_X_visibility_requires_csrf_and_disables_public_routes()
    {
        var service = new Mock<IAdminService>(MockBehavior.Strict);
        var settings = new RaioXSettings(false, "");
        service.Setup(x => x.SaveRaioXSettingsAsync(settings, "test-actor", It.IsAny<CancellationToken>())).ReturnsAsync(settings);
        service.Setup(x => x.RaioXSettingsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(settings);
        using var factory = Factory(service, true).WithWebHostBuilder(web => web.ConfigureServices(s =>
        {
            s.RemoveAll<IViwQueries>();
            s.AddSingleton(new Mock<IViwQueries>(MockBehavior.Strict).Object);
        }));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Administrator");
        (await client.PutAsJsonAsync("/api/admin/raio-x", settings)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/admin/session/csrf");
        client.DefaultRequestHeaders.Add("X-VIW-CSRF", csrf!.Token);
        (await client.PutAsJsonAsync("/api/admin/raio-x", settings)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetFromJsonAsync<RaioXVisibility>("/api/v1/raio-x/visibility"))!.Enabled.ShouldBeFalse();
        foreach (var suffix in new[] { "", $"/players/{Guid.NewGuid()}", $"/registrations/{Guid.NewGuid()}" })
            (await client.GetAsync("/api/v1/raio-x" + suffix)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        service.VerifyAll();
    }

    [Fact]
    public async Task Home_publication_requires_administrator_and_csrf()
    {
        var service = new Mock<IAdminService>(MockBehavior.Strict);
        var home = Viw.Contracts.Catalog.HomeContent.Default;
        service.Setup(x => x.SaveHomeAsync(It.IsAny<Viw.Contracts.Catalog.HomeContent>(), "test-actor",
            It.IsAny<CancellationToken>())).ReturnsAsync(home);
        using var factory = Factory(service, true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Administrator");
        (await client.PutAsJsonAsync("/api/admin/home", home)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/admin/session/csrf");
        client.DefaultRequestHeaders.Add("X-VIW-CSRF", csrf!.Token);
        (await client.PutAsJsonAsync("/api/admin/home", home)).StatusCode.ShouldBe(HttpStatusCode.OK);
        service.VerifyAll();
    }

    [Fact]
    public async Task Editor_cannot_close_a_championship()
    {
        using var factory = Factory(testAuthentication:true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role","Editor");
        using var response = await client.PostAsJsonAsync($"/api/admin/championships/{Guid.NewGuid()}/closure",
            new CloseEditionCommand("AAAAAAAAAAA=", Guid.NewGuid(), "Conferência da final"));
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
    [Fact]
    public async Task Mutation_without_csrf_does_not_reach_service()
    {
        // Arrange
        var service=new Mock<IAdminService>(MockBehavior.Strict);using var factory=Factory(service,true);using var client=factory.CreateClient();client.DefaultRequestHeaders.Add("X-Test-Role","Editor");
        // Act
        using var response=await client.PutAsJsonAsync("/api/admin/players/"+Guid.NewGuid(),new PersonCommand {Name="Léo Reis",Slug="leo-reis",Reason="Correção oficial",Version="AAAAAAAAAAA="});
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);service.VerifyNoOtherCalls();
    }
    [Fact]
    public async Task Valid_mutation_uses_authenticated_actor_and_csrf()
    {
        // Arrange
        var id=Guid.NewGuid();var service=new Mock<IAdminService>(MockBehavior.Strict);
        service.Setup(x=>x.UpdatePersonAsync(false,id,It.Is<PersonCommand>(c=>c.Name=="Léo Reis"),"test-actor",It.IsAny<CancellationToken>())).ReturnsAsync(new PersonRow(id,"Léo Reis","leo-reis",null,"AAAAAAAAAAA="));
        using var factory=Factory(service,true);using var client=factory.CreateClient();client.DefaultRequestHeaders.Add("X-Test-Role","Editor");
        var csrf=await client.GetFromJsonAsync<CsrfResponse>("/api/admin/session/csrf");client.DefaultRequestHeaders.Add("X-VIW-CSRF",csrf!.Token);
        // Act
        using var response=await client.PutAsJsonAsync("/api/admin/players/"+id,new PersonCommand {Name="Léo Reis",Slug="leo-reis",Reason="Correção oficial",Version="AAAAAAAAAAA="});
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);service.VerifyAll();
    }
    [Fact]
    public async Task Production_rejects_plain_http_for_admin()
    {
        // Arrange
        using var factory=Factory(environment:"Production");using var client=factory.CreateClient(new() {BaseAddress=new Uri("http://localhost"),AllowAutoRedirect=false});
        // Act
        using var response=await client.GetAsync("/api/admin/session/csrf");
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
    [Fact]
    public async Task Invalid_admin_query_is_rejected_before_service()
    {
        // Arrange
        var service=new Mock<IAdminService>(MockBehavior.Strict);using var factory=Factory(service,true);using var client=factory.CreateClient();client.DefaultRequestHeaders.Add("X-Test-Role","Editor");
        // Act
        using var response=await client.GetAsync("/api/admin/players?page=0");
        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);service.VerifyNoOtherCalls();
    }
    [Theory]
    [InlineData("Resolvido")]
    [InlineData("Fechado")]
    public async Task Wiki_reports_are_reviewed_once_and_preserve_the_decision(string status)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var key = Guid.NewGuid().ToString("N");
        var id = Guid.NewGuid();
        var queries = new Mock<IViwQueries>();
        queries.Setup(q => q.PlayerByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PlayerResponse(id, "leo", "Leo", null));
        using var factory = Factory(testAuthentication: true).WithWebHostBuilder(web => web
            .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> {
                ["Visits:Key"] = key, ["Site:PublicBaseUrl"] = "https://portal.viw.test/"
            }))
            .ConfigureServices(s => {
                s.AddSingleton(queries.Object);
                s.RemoveAll<DbContextOptions<AdminIdentityDbContext>>();
                s.RemoveAll<IDbContextOptionsConfiguration<AdminIdentityDbContext>>();
                s.AddDbContext<AdminIdentityDbContext>(o => o.UseSqlite(connection));
            }));
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AdminIdentityDbContext>().Database.EnsureCreatedAsync();
        using var client = factory.CreateClient();
        var path = $"/internal/wiki-reports/{id}";
        var input = new { category = "Equipe incorreta", incorrectTeams = "Aurora", details = "Não jogou em 2025." };
        (await client.PostAsJsonAsync(path, input)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Add("X-Viw-Visits", key);
        (await client.PostAsJsonAsync(path, input)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        client.DefaultRequestHeaders.Add("X-Test-Role", "Editor");
        const string reports = "/api/admin/wiki-reports";
        (await client.GetFromJsonAsync<int>(reports + "/unread")).ShouldBe(1);
        var list = await client.GetFromJsonAsync<System.Text.Json.JsonElement>(reports + "?status=Enviado");
        list.GetProperty("portalBaseUrl").GetString().ShouldBe("https://portal.viw.test");
        var item = list.GetProperty("items")[0];
        item.GetProperty("incorrectTeams").GetString().ShouldBe("Aurora");
        item.GetProperty("playerId").GetGuid().ShouldBe(id);
        var url = $"{reports}/{item.GetProperty("id").GetGuid()}";
        (await client.PostAsJsonAsync(url + "/read", new {})).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/admin/session/csrf");
        client.DefaultRequestHeaders.Add("X-VIW-CSRF", csrf!.Token);
        var decision = new { status, resolution = "Conferido na súmula" };
        (await client.PostAsJsonAsync(url + "/finish", decision)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await client.PostAsJsonAsync(url + "/read", new {})).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetFromJsonAsync<int>(reports + "/unread")).ShouldBe(0);
        (await client.PostAsJsonAsync(url + "/finish", new { status, resolution = " " })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync(url + "/finish", decision)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PostAsJsonAsync(url + "/finish", new { status, resolution = "Outra decisão" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var reopened = await client.PostAsJsonAsync(url + "/read", new {});
        var result = await reopened.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        result.GetProperty("status").GetString().ShouldBe(status);
        result.GetProperty("resolution").GetString().ShouldBe(decision.resolution);
        result.GetProperty("finishedBy").GetString().ShouldBe("Editor Teste");
    }

    private sealed record CsrfResponse(string Token);
    private sealed class TestAdminHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,ILoggerFactory logger,UrlEncoder encoder):AuthenticationHandler<AuthenticationSchemeOptions>(options,logger,encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if(!Request.Headers.TryGetValue("X-Test-Role",out var role))return Task.FromResult(AuthenticateResult.NoResult());
            var claims=new[]{new Claim(ClaimTypes.NameIdentifier,"test-actor"),new Claim(ClaimTypes.Name,"Editor Teste"),new Claim(ClaimTypes.Role,role.ToString())};
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims,Scheme.Name)),Scheme.Name)));
        }
    }
}
