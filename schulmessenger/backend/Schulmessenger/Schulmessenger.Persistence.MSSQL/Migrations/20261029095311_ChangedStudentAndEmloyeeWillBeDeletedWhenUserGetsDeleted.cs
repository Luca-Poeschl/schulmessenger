using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schulmessenger.Persistence.MSSQL.Migrations
{
    /// <inheritdoc />
    public partial class ChangedStudentAndEmloyeeWillBeDeletedWhenUserGetsDeleted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Employee_User_UserId",
                schema: "schulmessenger",
                table: "Employee");

            migrationBuilder.DropForeignKey(
                name: "FK_Student_User_UserId",
                schema: "schulmessenger",
                table: "Student");

            migrationBuilder.AddForeignKey(
                name: "FK_Employee_User_UserId",
                schema: "schulmessenger",
                table: "Employee",
                column: "UserId",
                principalSchema: "schulmessenger",
                principalTable: "User",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Student_User_UserId",
                schema: "schulmessenger",
                table: "Student",
                column: "UserId",
                principalSchema: "schulmessenger",
                principalTable: "User",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Employee_User_UserId",
                schema: "schulmessenger",
                table: "Employee");

            migrationBuilder.DropForeignKey(
                name: "FK_Student_User_UserId",
                schema: "schulmessenger",
                table: "Student");

            migrationBuilder.AddForeignKey(
                name: "FK_Employee_User_UserId",
                schema: "schulmessenger",
                table: "Employee",
                column: "UserId",
                principalSchema: "schulmessenger",
                principalTable: "User",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Student_User_UserId",
                schema: "schulmessenger",
                table: "Student",
                column: "UserId",
                principalSchema: "schulmessenger",
                principalTable: "User",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
