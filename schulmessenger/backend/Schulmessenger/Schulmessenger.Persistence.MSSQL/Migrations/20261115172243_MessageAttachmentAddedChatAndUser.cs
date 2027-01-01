using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schulmessenger.Persistence.MSSQL.Migrations
{
    /// <inheritdoc />
    public partial class MessageAttachmentAddedChatAndUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MessageAttachment_Message_MessageId",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.AlterColumn<string>(
                name: "Username",
                schema: "schulmessenger",
                table: "User",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "LastName",
                schema: "schulmessenger",
                table: "User",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "FirstName",
                schema: "schulmessenger",
                table: "User",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<Guid>(
                name: "ChatId",
                schema: "schulmessenger",
                table: "MessageAttachment",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                schema: "schulmessenger",
                table: "MessageAttachment",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                schema: "schulmessenger",
                table: "MessageAttachment",
                type: "uniqueidentifier",
                nullable: true);
            
            migrationBuilder.Sql("""
                                 EXEC(N'
                                     UPDATE ma
                                     SET ma.ChatId = m.ChatId,
                                         ma.UserId = m.SenderId,
                                         ma.CreatedAt = m.SentAt
                                     FROM schulmessenger.MessageAttachment AS ma
                                     INNER JOIN schulmessenger.Message AS m ON ma.MessageId = m.MessageId;
                                     DELETE FROM schulmessenger.MessageAttachment
                                     WHERE ChatId = ''00000000-0000-0000-0000-000000000000'';
                                 ');
                                 """);

            migrationBuilder.CreateIndex(
                name: "IX_User_Username",
                schema: "schulmessenger",
                table: "User",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MessageAttachment_ChatId",
                schema: "schulmessenger",
                table: "MessageAttachment",
                column: "ChatId");

            migrationBuilder.CreateIndex(
                name: "IX_MessageAttachment_UserId",
                schema: "schulmessenger",
                table: "MessageAttachment",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Class_ClassName",
                schema: "schulmessenger",
                table: "Class",
                column: "ClassName",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MessageAttachment_Chat_ChatId",
                schema: "schulmessenger",
                table: "MessageAttachment",
                column: "ChatId",
                principalSchema: "schulmessenger",
                principalTable: "Chat",
                principalColumn: "ChatId");

            migrationBuilder.AddForeignKey(
                name: "FK_MessageAttachment_Message_MessageId",
                schema: "schulmessenger",
                table: "MessageAttachment",
                column: "MessageId",
                principalSchema: "schulmessenger",
                principalTable: "Message",
                principalColumn: "MessageId");

            migrationBuilder.AddForeignKey(
                name: "FK_MessageAttachment_User_UserId",
                schema: "schulmessenger",
                table: "MessageAttachment",
                column: "UserId",
                principalSchema: "schulmessenger",
                principalTable: "User",
                principalColumn: "UserId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MessageAttachment_Chat_ChatId",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.DropForeignKey(
                name: "FK_MessageAttachment_Message_MessageId",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.DropForeignKey(
                name: "FK_MessageAttachment_User_UserId",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.DropIndex(
                name: "IX_User_Username",
                schema: "schulmessenger",
                table: "User");

            migrationBuilder.DropIndex(
                name: "IX_MessageAttachment_ChatId",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.DropIndex(
                name: "IX_MessageAttachment_UserId",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.DropIndex(
                name: "IX_Class_ClassName",
                schema: "schulmessenger",
                table: "Class");

            migrationBuilder.DropColumn(
                name: "ChatId",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.DropColumn(
                name: "UserId",
                schema: "schulmessenger",
                table: "MessageAttachment");

            migrationBuilder.AlterColumn<string>(
                name: "Username",
                schema: "schulmessenger",
                table: "User",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50);

            migrationBuilder.AlterColumn<string>(
                name: "LastName",
                schema: "schulmessenger",
                table: "User",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50);

            migrationBuilder.AlterColumn<string>(
                name: "FirstName",
                schema: "schulmessenger",
                table: "User",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50);

            migrationBuilder.AddForeignKey(
                name: "FK_MessageAttachment_Message_MessageId",
                schema: "schulmessenger",
                table: "MessageAttachment",
                column: "MessageId",
                principalSchema: "schulmessenger",
                principalTable: "Message",
                principalColumn: "MessageId",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
