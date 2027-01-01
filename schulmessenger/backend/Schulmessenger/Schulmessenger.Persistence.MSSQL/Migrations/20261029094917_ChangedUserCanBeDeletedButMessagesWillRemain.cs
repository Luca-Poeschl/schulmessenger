using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schulmessenger.Persistence.MSSQL.Migrations
{
    /// <inheritdoc />
    public partial class ChangedUserCanBeDeletedButMessagesWillRemain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Message_User_SenderId",
                schema: "schulmessenger",
                table: "Message");

            migrationBuilder.AddForeignKey(
                name: "FK_Message_User_SenderId",
                schema: "schulmessenger",
                table: "Message",
                column: "SenderId",
                principalSchema: "schulmessenger",
                principalTable: "User",
                principalColumn: "UserId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Message_User_SenderId",
                schema: "schulmessenger",
                table: "Message");

            migrationBuilder.AddForeignKey(
                name: "FK_Message_User_SenderId",
                schema: "schulmessenger",
                table: "Message",
                column: "SenderId",
                principalSchema: "schulmessenger",
                principalTable: "User",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
