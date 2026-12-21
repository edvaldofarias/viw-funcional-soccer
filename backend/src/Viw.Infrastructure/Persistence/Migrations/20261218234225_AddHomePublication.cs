using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Viw.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHomePublication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HomePhoto",
                schema: "viw",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Jpeg = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    Visible = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomePhoto", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HomePublication",
                schema: "viw",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Slot = table.Column<byte>(type: "tinyint", nullable: false),
                    ContentJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomePublication", x => x.Id);
                    table.CheckConstraint("CK_HomePublication_Content", "[Slot] = 1 AND ISJSON([ContentJson]) = 1");
                });

            migrationBuilder.CreateTable(
                name: "HomeInstructor",
                schema: "viw",
                columns: table => new
                {
                    CoachId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PublicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Bio = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    PhotoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomeInstructor", x => x.CoachId);
                    table.ForeignKey(
                        name: "FK_HomeInstructor_Coach_CoachId",
                        column: x => x.CoachId,
                        principalSchema: "viw",
                        principalTable: "Coach",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HomeInstructor_HomePhoto_PhotoId",
                        column: x => x.PhotoId,
                        principalSchema: "viw",
                        principalTable: "HomePhoto",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HomeInstructor_HomePublication_PublicationId",
                        column: x => x.PublicationId,
                        principalSchema: "viw",
                        principalTable: "HomePublication",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HomeInstructor_PhotoId",
                schema: "viw",
                table: "HomeInstructor",
                column: "PhotoId");

            migrationBuilder.CreateIndex(
                name: "IX_HomeInstructor_PublicationId",
                schema: "viw",
                table: "HomeInstructor",
                column: "PublicationId");

            migrationBuilder.CreateIndex(
                name: "IX_HomePublication_Slot",
                schema: "viw",
                table: "HomePublication",
                column: "Slot",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HomeInstructor",
                schema: "viw");

            migrationBuilder.DropTable(
                name: "HomePhoto",
                schema: "viw");

            migrationBuilder.DropTable(
                name: "HomePublication",
                schema: "viw");
        }
    }
}
