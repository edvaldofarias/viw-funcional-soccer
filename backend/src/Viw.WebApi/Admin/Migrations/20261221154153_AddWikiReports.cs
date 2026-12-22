using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Viw.WebApi.Admin.Migrations
{
    /// <inheritdoc />
    public partial class AddWikiReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WikiReports",
                schema: "admin",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlayerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlayerName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Edition = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    MissingTeams = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IncorrectTeams = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RelatedPlayer = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Details = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Evidence = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ReadAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Resolution = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: true),
                    FinishedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WikiReports", x => x.Id);
                    table.CheckConstraint("CK_WikiReports_Status", "[Status] IN ('Enviado','Lido','Resolvido','Fechado')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_WikiReports_Status_CreatedAt",
                schema: "admin",
                table: "WikiReports",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WikiReports",
                schema: "admin");
        }
    }
}
