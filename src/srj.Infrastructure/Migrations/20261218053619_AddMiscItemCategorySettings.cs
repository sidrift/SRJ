using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace srj.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMiscItemCategorySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsMisc",
                table: "ItemCategories",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "MiscItemCategorySettings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ItemCategoryId = table.Column<long>(type: "bigint", nullable: false),
                    PurityInPercentage = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    MakingChargeType = table.Column<int>(type: "integer", nullable: true),
                    MakingChargePercentage = table.Column<decimal>(type: "numeric(10,2)", nullable: true),
                    MakingChargeWeight = table.Column<decimal>(type: "numeric(10,2)", nullable: true),
                    HallMarkCharge = table.Column<decimal>(type: "numeric(10,2)", nullable: true),
                    SilverMakingChargePerGram = table.Column<decimal>(type: "numeric", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MiscItemCategorySettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MiscItemCategorySettings_ItemCategories_ItemCategoryId",
                        column: x => x.ItemCategoryId,
                        principalTable: "ItemCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MiscItemCategorySettings_ItemCategoryId",
                table: "MiscItemCategorySettings",
                column: "ItemCategoryId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MiscItemCategorySettings");

            migrationBuilder.DropColumn(
                name: "IsMisc",
                table: "ItemCategories");
        }
    }
}
