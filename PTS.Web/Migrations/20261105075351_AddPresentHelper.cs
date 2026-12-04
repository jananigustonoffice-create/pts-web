using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PTS.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddPresentHelper : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PresentHelper",
                table: "ManufacturingOrders",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PresentHelper",
                table: "ManufacturingOrders");
        }
    }
}
