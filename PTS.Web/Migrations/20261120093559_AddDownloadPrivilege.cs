using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PTS.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddDownloadPrivilege : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CanDownload",
                table: "UserScreenPermissions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // downloads were open to anyone who could view a screen, so keep that for already-saved privileges
            migrationBuilder.Sql("UPDATE UserScreenPermissions SET CanDownload = CanView");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CanDownload",
                table: "UserScreenPermissions");
        }
    }
}
