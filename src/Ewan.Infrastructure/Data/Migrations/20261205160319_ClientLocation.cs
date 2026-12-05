using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ewan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ClientLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "lat",
                table: "users",
                type: "double",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "lng",
                table: "users",
                type: "double",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "location_description",
                table: "users",
                type: "text",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "lat",
                table: "users");

            migrationBuilder.DropColumn(
                name: "lng",
                table: "users");

            migrationBuilder.DropColumn(
                name: "location_description",
                table: "users");
        }
    }
}
