using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ABook.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStoryChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StoryChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BookId = table.Column<int>(type: "integer", nullable: false),
                    CharacterCardId = table.Column<int>(type: "integer", nullable: true),
                    LocationCardId = table.Column<int>(type: "integer", nullable: true),
                    FromChapterId = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoryChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoryChanges_Books_BookId",
                        column: x => x.BookId,
                        principalTable: "Books",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StoryChanges_Chapters_FromChapterId",
                        column: x => x.FromChapterId,
                        principalTable: "Chapters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StoryChanges_CharacterCards_CharacterCardId",
                        column: x => x.CharacterCardId,
                        principalTable: "CharacterCards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StoryChanges_LocationCards_LocationCardId",
                        column: x => x.LocationCardId,
                        principalTable: "LocationCards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoryChanges_BookId",
                table: "StoryChanges",
                column: "BookId");

            migrationBuilder.CreateIndex(
                name: "IX_StoryChanges_CharacterCardId",
                table: "StoryChanges",
                column: "CharacterCardId");

            migrationBuilder.CreateIndex(
                name: "IX_StoryChanges_FromChapterId",
                table: "StoryChanges",
                column: "FromChapterId");

            migrationBuilder.CreateIndex(
                name: "IX_StoryChanges_LocationCardId",
                table: "StoryChanges",
                column: "LocationCardId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StoryChanges");
        }
    }
}
