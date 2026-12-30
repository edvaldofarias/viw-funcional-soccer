using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Viw.WebApi.Admin.Migrations
{
    /// <inheritdoc />
    public partial class AddVisitSearchTerm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SearchTerm",
                schema: "admin",
                table: "Visits",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SearchTerm",
                schema: "admin",
                table: "Visits");
        }
    }
}
