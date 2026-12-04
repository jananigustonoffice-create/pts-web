using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PTS.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddFactoryRegion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Region",
                table: "Factories",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Sri Lanka");   // existing factories start as Sri Lanka; edit any that are international
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Region",
                table: "Factories");
        }
    }
}
