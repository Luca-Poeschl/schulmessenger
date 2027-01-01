using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schulmessenger.Persistence.MSSQL.Migrations
{
    /// <inheritdoc />
    public partial class AddedIsSystemArchivedAndIsArchived : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "IsArchived",
                schema: "schulmessenger",
                table: "Chat",
                newName: "IsSystemArchived");

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                schema: "schulmessenger",
                table: "UserChat",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsArchived",
                schema: "schulmessenger",
                table: "UserChat");

            migrationBuilder.RenameColumn(
                name: "IsSystemArchived",
                schema: "schulmessenger",
                table: "Chat",
                newName: "IsArchived");
        }
    }
}
