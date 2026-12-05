using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ewan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FeatureFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "features",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true); // existing features are live: backfill active, not the CLR default

            migrationBuilder.AddColumn<int>(
                name: "ordering",
                table: "features",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_active",
                table: "features");

            migrationBuilder.DropColumn(
                name: "ordering",
                table: "features");
        }
    }
}
