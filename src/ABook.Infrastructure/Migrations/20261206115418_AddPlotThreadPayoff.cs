using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ABook.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlotThreadPayoff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Payoff",
                table: "PlotThreadVersions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "LastAdvancedChapterId",
                table: "PlotThreads",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Payoff",
                table: "PlotThreads",
                type: "text",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Payoff",
                table: "PlotThreadVersions");

            migrationBuilder.DropColumn(
                name: "LastAdvancedChapterId",
                table: "PlotThreads");

            migrationBuilder.DropColumn(
                name: "Payoff",
                table: "PlotThreads");
        }
    }
}
