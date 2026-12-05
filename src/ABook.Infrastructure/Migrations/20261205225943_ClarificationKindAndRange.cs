using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ABook.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClarificationKindAndRange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FromChapterId",
                table: "Clarifications",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Clarifications",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Memo");

            migrationBuilder.AddColumn<int>(
                name: "ToChapterId",
                table: "Clarifications",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FromChapterId",
                table: "Clarifications");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Clarifications");

            migrationBuilder.DropColumn(
                name: "ToChapterId",
                table: "Clarifications");
        }
    }
}
