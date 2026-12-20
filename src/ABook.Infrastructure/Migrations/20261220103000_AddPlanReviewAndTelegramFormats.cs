using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ABook.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanReviewAndTelegramFormats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TelegramFileFormat",
                table: "Users",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "FileFormat",
                table: "TelegramBindings",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "html",
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10,
                oldDefaultValue: "epub");

            migrationBuilder.AddColumn<string>(
                name: "FileFormat",
                table: "TelegramBindCodes",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PlanReviewEnabled",
                table: "Books",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TelegramFileFormat",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "FileFormat",
                table: "TelegramBindCodes");

            migrationBuilder.DropColumn(
                name: "PlanReviewEnabled",
                table: "Books");

            migrationBuilder.AlterColumn<string>(
                name: "FileFormat",
                table: "TelegramBindings",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "epub",
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10,
                oldDefaultValue: "html");
        }
    }
}
