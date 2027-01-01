using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schulmessenger.Persistence.MSSQL.Migrations
{
    /// <inheritdoc />
    public partial class AddedClassGroupsAndDeactivatedAtToUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "LastLoginAt",
                schema: "schulmessenger",
                table: "User",
                type: "datetimeoffset",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "CreatedAt",
                schema: "schulmessenger",
                table: "User",
                type: "datetimeoffset",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeactivatedAt",
                schema: "schulmessenger",
                table: "User",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "ExpiresAt",
                schema: "schulmessenger",
                table: "RefreshToken",
                type: "datetimeoffset",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "CreatedAt",
                schema: "schulmessenger",
                table: "RefreshToken",
                type: "datetimeoffset",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AddColumn<Guid>(
                name: "ClassId",
                schema: "schulmessenger",
                table: "Chat",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                schema: "schulmessenger",
                table: "Chat",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SchoolYear",
                schema: "schulmessenger",
                table: "Chat",
                type: "nvarchar(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Chat_ClassId_SchoolYear",
                schema: "schulmessenger",
                table: "Chat",
                columns: new[] { "ClassId", "SchoolYear" },
                unique: true,
                filter: "[ClassId] IS NOT NULL AND [SchoolYear] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Chat_Class_ClassId",
                schema: "schulmessenger",
                table: "Chat",
                column: "ClassId",
                principalSchema: "schulmessenger",
                principalTable: "Class",
                principalColumn: "ClassId",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Chat_Class_ClassId",
                schema: "schulmessenger",
                table: "Chat");

            migrationBuilder.DropIndex(
                name: "IX_Chat_ClassId_SchoolYear",
                schema: "schulmessenger",
                table: "Chat");

            migrationBuilder.DropColumn(
                name: "DeactivatedAt",
                schema: "schulmessenger",
                table: "User");

            migrationBuilder.DropColumn(
                name: "ClassId",
                schema: "schulmessenger",
                table: "Chat");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                schema: "schulmessenger",
                table: "Chat");

            migrationBuilder.DropColumn(
                name: "SchoolYear",
                schema: "schulmessenger",
                table: "Chat");

            migrationBuilder.AlterColumn<DateTime>(
                name: "LastLoginAt",
                schema: "schulmessenger",
                table: "User",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "datetimeoffset");

            migrationBuilder.AlterColumn<DateTime>(
                name: "CreatedAt",
                schema: "schulmessenger",
                table: "User",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "datetimeoffset");

            migrationBuilder.AlterColumn<DateTime>(
                name: "ExpiresAt",
                schema: "schulmessenger",
                table: "RefreshToken",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "datetimeoffset");

            migrationBuilder.AlterColumn<DateTime>(
                name: "CreatedAt",
                schema: "schulmessenger",
                table: "RefreshToken",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "datetimeoffset");
        }
    }
}
