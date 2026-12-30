using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Viw.Application.Admin;
using Viw.Infrastructure.Admin;
using Viw.IntegrationTests.Support;
using Viw.WebApi.Admin;

namespace Viw.IntegrationTests.Admin;

public sealed class AdminIdentitySqlTests
{
    [Fact]
    public async Task Deployment_bootstrap_creates_only_the_first_account_and_preserves_manual_guard()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Admin:BootstrapEmail"] = "initial@viw.test";
        var password = Guid.NewGuid() + "!Test9";
        builder.Configuration["Admin:BootstrapPassword"] = password;
        builder.AddViwAdmin(null);
        builder.Services.RemoveAll<IDbContextOptionsConfiguration<AdminIdentityDbContext>>();
        builder.Services.AddDbContext<AdminIdentityDbContext>(options => options.UseSqlite(connection));
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminIdentityDbContext>();
        await db.Database.EnsureCreatedAsync();

        await app.BootstrapAdminAsync(skipExisting: true);
        app.Configuration["Admin:BootstrapEmail"] = "another@viw.test";
        app.Configuration["Admin:BootstrapPassword"] = Guid.NewGuid() + "!Test9";
        await app.BootstrapAdminAsync(skipExisting: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => app.BootstrapAdminAsync());

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AdminUser>>();
        var user = await users.Users.SingleAsync();
        user.Email.ShouldBe("initial@viw.test");
        (await users.CheckPasswordAsync(user, password)).ShouldBeTrue();
        (await users.IsInRoleAsync(user, "Administrator")).ShouldBeTrue();
        (await db.SecurityEvents.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Visits_require_a_server_key_group_sessions_and_count_only_page_views()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var key = Guid.NewGuid().ToString("N");
        var admin = new Mock<IAdminService>();
        admin.Setup(x => x.PlayerNamesAsync(It.IsAny<string[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string> { ["atleta"] = "Michel" });
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web => web.UseEnvironment("Development")
            .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> {
                ["ConnectionStrings:ViwDatabase"] = "", ["Visits:Key"] = key, ["Site:PublicBaseUrl"] = "https://portal.viw.test/"
            })).ConfigureServices(s => {
                s.AddSingleton(admin.Object);
                s.RemoveAll<DbContextOptions<AdminIdentityDbContext>>();
                s.RemoveAll<IDbContextOptionsConfiguration<AdminIdentityDbContext>>();
                s.AddDbContext<AdminIdentityDbContext>(o => o.UseSqlite(connection));
            }));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminIdentityDbContext>();
        await db.Database.EnsureCreatedAsync();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        (await roles.CreateAsync(new IdentityRole<Guid>("Administrator"))).Succeeded.ShouldBeTrue();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AdminUser>>();
        var user = new AdminUser { UserName = "owner@viw.test", Email = "owner@viw.test" };
        var password = Guid.NewGuid() + "!Test9";
        (await users.CreateAsync(user, password)).Succeeded.ShouldBeTrue();
        (await users.AddToRoleAsync(user, "Administrator")).Succeeded.ShouldBeTrue();
        using var portal = factory.CreateClient();
        var visit = new Viw.Contracts.Admin.PortalVisit(Guid.NewGuid(), "/campeonatos/copa-a", "Celular", "BR");
        (await portal.PostAsJsonAsync("/internal/visits", visit)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        portal.DefaultRequestHeaders.Add("X-Viw-Visits", key);
        (await portal.PostAsJsonAsync("/internal/visits", visit with { Path = "/wiki?busca=privada" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        foreach (var path in new[] { visit.Path, visit.Path + "/jogos", "/wiki/jogadores/atleta" })
            (await portal.PostAsJsonAsync("/internal/visits", visit with { Path = path })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var client = factory.CreateClient();
        var csrf = await client.GetFromJsonAsync<Csrf>("/api/admin/session/csrf");
        client.DefaultRequestHeaders.Add("X-VIW-CSRF", csrf!.Token);
        (await client.PostAsJsonAsync("/api/admin/session/login", new { user.Email, Password = "errada" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PostAsJsonAsync("/api/admin/session/login", new { user.Email, password })).StatusCode.ShouldBe(HttpStatusCode.OK);
        client.DefaultRequestHeaders.Remove("X-VIW-CSRF");
        csrf = await client.GetFromJsonAsync<Csrf>("/api/admin/session/csrf");
        client.DefaultRequestHeaders.Add("X-VIW-CSRF", csrf!.Token);
        (await client.PostAsJsonAsync("/api/admin/visits", new { path = "/players" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var report = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/admin/visits");
        report.GetProperty("active").GetInt32().ShouldBe(2);
        report.GetProperty("sessions").GetInt32().ShouldBe(2);
        report.GetProperty("views").GetInt32().ShouldBe(4);
        report.GetProperty("cups")[0].GetProperty("views").GetInt32().ShouldBe(2);
        report.GetProperty("players")[0].GetProperty("name").GetString().ShouldBe("Michel");
        report.GetProperty("failed").GetInt32().ShouldBe(1);
        report.GetProperty("successful").GetInt32().ShouldBe(1);
        report.GetProperty("recent")[0].GetProperty("account").GetString().ShouldBe(user.Email);
        report.GetRawText().ShouldNotContain(password);
        report.GetProperty("searches").GetArrayLength().ShouldBe(0);
        report.GetProperty("portalBaseUrl").GetString().ShouldBe("https://portal.viw.test");
        for (var i = 1; i <= 5; i++)
        {
            foreach (var path in new[] { $"/campeonatos/copa-{i}", $"/wiki/jogadores/jogador-{i}" })
                db.Visits.Add(new Visit { Visitor = visit.Visitor, Event = "Portal", Path = path, Device = visit.Device });
        }
        db.Visits.Add(new Visit { Visitor = visit.Visitor, Event = "Portal", Path = "/antiga", Device = visit.Device, AtUtc = DateTime.UtcNow.AddDays(-2) });
        await db.SaveChangesAsync();
        var today = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/admin/visits?days=1");
        today.GetProperty("pages").GetArrayLength().ShouldBe(13);
        today.GetProperty("cups").GetArrayLength().ShouldBe(6);
        today.GetProperty("players").GetArrayLength().ShouldBe(6);
        foreach (var term in new[] { " Léo ", "LÉO", "Reis", " " })
            (await portal.PostAsJsonAsync("/internal/visits", visit with { Path = "/wiki", SearchTerm = term }))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await portal.PostAsJsonAsync("/internal/visits", visit with { Path = "/wiki", SearchTerm = new string('a', 101) }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        db.Visits.Add(new Visit { Visitor = visit.Visitor, Event = "Portal", Path = "/duas-horas", Device = visit.Device, AtUtc = DateTime.UtcNow.AddHours(-2) });
        db.Visits.Add(new Visit { Visitor = visit.Visitor, Event = "Portal", Path = "/wiki", Device = visit.Device,
            AtUtc = DateTime.UtcNow.AddHours(-2), SearchTerm = "termo antigo" });
        await db.SaveChangesAsync();
        var hour = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/admin/visits?minutes=60");
        var threeHours = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/admin/visits?minutes=180");
        hour.GetProperty("pages").EnumerateArray().ShouldNotContain(p => p.GetProperty("name").GetString() == "/duas-horas");
        threeHours.GetProperty("pages").EnumerateArray().ShouldContain(p => p.GetProperty("name").GetString() == "/duas-horas");
        var searches = hour.GetProperty("searches");
        searches.EnumerateArray().Select(x => x.GetProperty("name").GetString()).ShouldBe(["léo", "reis"]);
        searches[0].GetProperty("count").GetInt32().ShouldBe(2);
        threeHours.GetProperty("searches").EnumerateArray().ShouldContain(x => x.GetProperty("name").GetString() == "termo antigo");
        hour.GetProperty("recent").EnumerateArray().Any(x => x.TryGetProperty("searchTerm", out _)).ShouldBeFalse();
        hour.GetProperty("recent").EnumerateArray().First(r => r.GetProperty("path").GetString() == "/wiki/jogadores/atleta")
            .GetProperty("playerName").GetString().ShouldBe("Michel");
        (await client.GetAsync("/api/admin/visits?minutes=10")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
    [Fact]
    public async Task Real_identity_login_cookie_csrf_password_change_and_logout_work_together()
    {
        // Arrange
        await using var connection=new SqliteConnection("Data Source=:memory:");await connection.OpenAsync();
        using var factory=new WebApplicationFactory<Program>().WithWebHostBuilder(web=>web.UseEnvironment("Development")
            .ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(new Dictionary<string,string?> {["ConnectionStrings:ViwDatabase"]=""}))
            .ConfigureServices(s=> {s.RemoveAll<DbContextOptions<AdminIdentityDbContext>>();s.RemoveAll<IDbContextOptionsConfiguration<AdminIdentityDbContext>>();s.AddDbContext<AdminIdentityDbContext>(o=>o.UseSqlite(connection));}));
        using(var scope=factory.Services.CreateScope()){
            var db=scope.ServiceProvider.GetRequiredService<AdminIdentityDbContext>();await db.Database.EnsureCreatedAsync();
            var roles=scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            (await roles.CreateAsync(new IdentityRole<Guid>("Editor"))).Succeeded.ShouldBeTrue();
            var users=scope.ServiceProvider.GetRequiredService<UserManager<AdminUser>>();var user=new AdminUser {UserName="editor@viw.test",Email="editor@viw.test"};
            (await users.CreateAsync(user,"Initial-Test!2026")).Succeeded.ShouldBeTrue();(await users.AddToRoleAsync(user,"Editor")).Succeeded.ShouldBeTrue();
        }
        using var client=factory.CreateClient();
        var before=await client.GetFromJsonAsync<Csrf>("/api/admin/session/csrf");client.DefaultRequestHeaders.Add("X-VIW-CSRF",before!.Token);
        // Act
        using var login=await client.PostAsJsonAsync("/api/admin/session/login",new {Email="editor@viw.test",Password="Initial-Test!2026"});
        using var me=await client.GetAsync("/api/admin/session");
        var token=await client.GetFromJsonAsync<Csrf>("/api/admin/session/csrf");client.DefaultRequestHeaders.Remove("X-VIW-CSRF");client.DefaultRequestHeaders.Add("X-VIW-CSRF",token!.Token);
        using var change=await client.PostAsJsonAsync("/api/admin/session/password",new {CurrentPassword="Initial-Test!2026",NewPassword="Updated-Test!2026"});
        var renewed=await client.GetFromJsonAsync<Csrf>("/api/admin/session/csrf");client.DefaultRequestHeaders.Remove("X-VIW-CSRF");client.DefaultRequestHeaders.Add("X-VIW-CSRF",renewed!.Token);
        using var logout=await client.PostAsJsonAsync("/api/admin/session/logout",new {});
        using var anonymous=await client.GetAsync("/api/admin/session");
        // Assert
        login.StatusCode.ShouldBe(HttpStatusCode.OK);me.StatusCode.ShouldBe(HttpStatusCode.OK);change.StatusCode.ShouldBe(HttpStatusCode.NoContent);logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        login.Headers.GetValues("Set-Cookie").ShouldContain(x=>x.Contains("httponly",StringComparison.OrdinalIgnoreCase));
    }
    [SqlServerFact]
    public async Task Identity_migrations_preserve_existing_competition_data()
    {
        // Arrange
        await using var database=await SqlServerTestDatabase.CreateAsync();
        var before=await database.Context.ChampionshipEditionRecords.CountAsync();
        await using var identity=new AdminIdentityDbContext(new DbContextOptionsBuilder<AdminIdentityDbContext>()
            .UseSqlServer(database.Context.Database.GetConnectionString(),sql=>sql.MigrationsHistoryTable("__AdminMigrationsHistory","admin")).Options);
        // Act
        await identity.Database.MigrateAsync();
        var migrations=await identity.Database.GetAppliedMigrationsAsync();
        identity.Visits.Add(new Visit { Visitor = Guid.NewGuid(), Event = "Portal", Path = "/campeonatos/copa-a/jogos", Device = "Celular" });
        identity.Visits.Add(new Visit { Visitor = Guid.NewGuid(), Event = "Portal", Path = "/wiki/jogadores/" + database.Data.Player.Slug, Device = "Celular" });
        identity.Visits.Add(new Visit { Visitor = Guid.NewGuid(), Event = "Portal", Path = "/wiki", Device = "Celular", SearchTerm = "lé o" });
        await identity.SaveChangesAsync();
        var recorder = new VisitRecorder(identity, Microsoft.Extensions.Logging.Abstractions.NullLogger<VisitRecorder>.Instance);
        var controller = new VisitsController(identity, new ConfigurationBuilder().Build(), recorder);
        var report = await controller.Report(new AdminService(database.Context));
        // Assert
        var result = report.ShouldBeOfType<Microsoft.AspNetCore.Mvc.OkObjectResult>();
        var reportJson = System.Text.Json.JsonSerializer.SerializeToElement(result.Value);
        reportJson.GetProperty("players")[0].GetProperty("Name").GetString().ShouldBe(database.Data.Player.DisplayName);
        var search = reportJson.GetProperty("searches").EnumerateArray().Single();
        search.GetProperty("Name").GetString().ShouldBe("lé o");
        search.GetProperty("Count").GetInt32().ShouldBe(1);
        migrations.ShouldNotBeEmpty();(await identity.Users.CountAsync()).ShouldBe(0);
        (await database.Context.ChampionshipEditionRecords.CountAsync()).ShouldBe(before);
    }
    private sealed record Csrf(string Token);
}
