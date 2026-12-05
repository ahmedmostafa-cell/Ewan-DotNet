using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ewan.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RejectReasonFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "type",
                table: "reject_reasons",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(255)",
                oldMaxLength: 255)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "category_id",
                table: "reject_reasons",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "desc",
                table: "reject_reason_translations",
                type: "text",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_reject_reasons_category_id",
                table: "reject_reasons",
                column: "category_id");

            migrationBuilder.AddForeignKey(
                name: "FK_reject_reasons_categories_category_id",
                table: "reject_reasons",
                column: "category_id",
                principalTable: "categories",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_reject_reasons_categories_category_id",
                table: "reject_reasons");

            migrationBuilder.DropIndex(
                name: "IX_reject_reasons_category_id",
                table: "reject_reasons");

            migrationBuilder.DropColumn(
                name: "category_id",
                table: "reject_reasons");

            migrationBuilder.DropColumn(
                name: "desc",
                table: "reject_reason_translations");

            migrationBuilder.UpdateData(
                table: "reject_reasons",
                keyColumn: "type",
                keyValue: null,
                column: "type",
                value: "");

            migrationBuilder.AlterColumn<string>(
                name: "type",
                table: "reject_reasons",
                type: "varchar(255)",
                maxLength: 255,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(255)",
                oldMaxLength: 255,
                oldNullable: true)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
        }
    }
}
