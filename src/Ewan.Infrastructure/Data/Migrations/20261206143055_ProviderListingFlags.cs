using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ewan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProviderListingFlags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "provider_listings",
                type: "tinyint(1)",
                nullable: false,
                // Existing listings were active (Laravel's provider_products.is_active default true); new rows set it.
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "ordering",
                table: "provider_listings",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_active",
                table: "provider_listings");

            migrationBuilder.DropColumn(
                name: "ordering",
                table: "provider_listings");
        }
    }
}
