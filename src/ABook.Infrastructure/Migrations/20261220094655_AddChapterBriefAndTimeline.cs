using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ABook.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddChapterBriefAndTimeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InnerLine",
                table: "Sections",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "KeepOut",
                table: "Sections",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "MustInclude",
                table: "Sections",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "StoryDate",
                table: "Sections",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "BirthDate",
                table: "CharacterCardVersions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "BirthDate",
                table: "CharacterCards",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "InnerLine",
                table: "ChapterVersions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "KeepOut",
                table: "ChapterVersions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "MustInclude",
                table: "ChapterVersions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "StoryDate",
                table: "ChapterVersions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "InnerAfter",
                table: "Chapters",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "InnerLine",
                table: "Chapters",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "KeepOut",
                table: "Chapters",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "MustInclude",
                table: "Chapters",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RelationshipsAfter",
                table: "Chapters",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "StoryDate",
                table: "Chapters",
                type: "text",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InnerLine",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "KeepOut",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "MustInclude",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "StoryDate",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "BirthDate",
                table: "CharacterCardVersions");

            migrationBuilder.DropColumn(
                name: "BirthDate",
                table: "CharacterCards");

            migrationBuilder.DropColumn(
                name: "InnerLine",
                table: "ChapterVersions");

            migrationBuilder.DropColumn(
                name: "KeepOut",
                table: "ChapterVersions");

            migrationBuilder.DropColumn(
                name: "MustInclude",
                table: "ChapterVersions");

            migrationBuilder.DropColumn(
                name: "StoryDate",
                table: "ChapterVersions");

            migrationBuilder.DropColumn(
                name: "InnerAfter",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "InnerLine",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "KeepOut",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "MustInclude",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "RelationshipsAfter",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "StoryDate",
                table: "Chapters");
        }
    }
}
