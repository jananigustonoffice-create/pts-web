using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PTS.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddUserFactory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FactoryId",
                table: "AspNetUsers",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FactoryId",
                table: "AspNetUsers");
        }
    }
}
