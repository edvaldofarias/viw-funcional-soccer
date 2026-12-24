using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Viw.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBestGoalkeeperAward : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM [viw].[AwardDefinition] WHERE [Code] = N'official-best-goalkeeper')
                    INSERT INTO [viw].[AwardDefinition] ([Id], [CreatedAt], [Code], [Name], [Scope], [RecipientKind])
                    VALUES ('79000000-0000-0000-0000-000000000007', SYSUTCDATETIME(),
                        N'official-best-goalkeeper', N'Melhor goleiro do campeonato', 0, 0);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM [viw].[AwardDefinition]
                WHERE [Id] = '79000000-0000-0000-0000-000000000007' AND [Code] = N'official-best-goalkeeper';
                """);
        }
    }
}
