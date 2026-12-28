using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turnora.Queue.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class VisitServiceTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "EndedAt",
                table: "Visits",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "StartedAt",
                table: "Visits",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EndedAt",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "StartedAt",
                table: "Visits");
        }
    }
}
