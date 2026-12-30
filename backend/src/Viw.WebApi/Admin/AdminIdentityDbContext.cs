using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
namespace Viw.WebApi.Admin;

/// <summary>Conta de acesso ao painel administrativo.</summary>
public sealed class AdminUser : IdentityUser<Guid> { }
/// <summary>Evento de segurança sem senhas, tokens ou hashes.</summary>
public sealed class SecurityEvent
{
    /// <summary>Identificador do registro.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Identificador do responsável autenticado.</summary>
    public string Actor { get; set; } = "";
    /// <summary>Ação de segurança sem credenciais.</summary>
    public string Action { get; set; } = "";
    /// <summary>Conta afetada pela ação.</summary>
    public Guid? SubjectId { get; set; }
    /// <summary>Instante UTC do evento.</summary>
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}
/// <summary>Contas e permissões isoladas no schema admin, com migrations próprias.</summary>
public sealed class AdminIdentityDbContext(DbContextOptions<AdminIdentityDbContext> options)
    : IdentityDbContext<AdminUser,IdentityRole<Guid>,Guid>(options)
{
    /// <summary>Eventos de gestão de acessos.</summary>
    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();
    /// <summary>Visualizações e tentativas de login dos últimos 30 dias.</summary>
    public DbSet<Visit> Visits => Set<Visit>();
    internal DbSet<WikiReport> WikiReports => Set<WikiReport>();
    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);builder.HasDefaultSchema("admin");
        builder.Entity<WikiReport>(e => {
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.ToTable(t => t.HasCheckConstraint("CK_WikiReports_Status", "[Status] IN ('Enviado','Lido','Resolvido','Fechado')"));
            e.Property(x => x.CreatedAt).HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
            e.Property(x => x.ReadAt).HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);
            e.Property(x => x.FinishedAt).HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);
        });
        builder.Entity<Visit>(e => {
            e.HasIndex(x => x.AtUtc);
            e.Property(x => x.Path).HasMaxLength(400);
            e.Property(x => x.SearchTerm).HasMaxLength(100);
            e.Property(x => x.Event).HasMaxLength(24);
            e.Property(x => x.Device).HasMaxLength(64);
            e.Property(x => x.Location).HasMaxLength(100);
            e.HasOne<AdminUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<SecurityEvent>(e=> {e.HasKey(x=>x.Id);e.Property(x=>x.Actor).HasMaxLength(200);e.Property(x=>x.Action).HasMaxLength(100);e.HasIndex(x=>x.OccurredAt);});
    }
}
/// <summary>Fábrica de migrations administrativas sem executar bootstrap.</summary>
public sealed class AdminIdentityDbContextFactory : IDesignTimeDbContextFactory<AdminIdentityDbContext>
{
    /// <inheritdoc />
    public AdminIdentityDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<AdminIdentityDbContext>()
        .UseSqlServer(Environment.GetEnvironmentVariable("ConnectionStrings__ViwDatabase") ?? throw new InvalidOperationException("Defina ConnectionStrings__ViwDatabase."), sql=>sql.MigrationsHistoryTable("__AdminMigrationsHistory","admin")).Options);
}
