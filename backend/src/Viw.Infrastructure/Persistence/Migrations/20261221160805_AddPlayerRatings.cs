using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Viw.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayerRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlayerRating",
                schema: "viw",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlayerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Voter = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Group = table.Column<int>(type: "int", nullable: false),
                    Skill = table.Column<int>(type: "int", nullable: false),
                    Pressure = table.Column<int>(type: "int", nullable: false),
                    Effort = table.Column<int>(type: "int", nullable: false),
                    FairPlay = table.Column<int>(type: "int", nullable: false),
                    Vision = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerRating", x => x.Id);
                    table.CheckConstraint("CK_PlayerRating_Scores", "[Group] BETWEEN 0 AND 5 AND [Skill] BETWEEN 0 AND 5 AND [Pressure] BETWEEN 0 AND 5 AND [Effort] BETWEEN 0 AND 5 AND [FairPlay] BETWEEN 0 AND 5 AND [Vision] BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "FK_PlayerRating_Player_PlayerId",
                        column: x => x.PlayerId,
                        principalSchema: "viw",
                        principalTable: "Player",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerRating_PlayerId_Voter",
                schema: "viw",
                table: "PlayerRating",
                columns: new[] { "PlayerId", "Voter" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlayerRating",
                schema: "viw");
        }
    }
}
