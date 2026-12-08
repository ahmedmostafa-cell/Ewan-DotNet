using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ewan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReturnFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "emoji",
                table: "returns",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "accepted_price",
                table: "return_items",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "emoji",
                table: "returns");

            migrationBuilder.DropColumn(
                name: "accepted_price",
                table: "return_items");
        }
    }
}
