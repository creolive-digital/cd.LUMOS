using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lumos.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "RegisteredDevices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "MemoryRecords",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "Conversations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "UserAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Email = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    PasswordHash = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    PasswordSalt = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    IsOwner = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsDisabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    LastLoginAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserAccounts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredDevices_UserId",
                table: "RegisteredDevices",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_MemoryRecords_UserId",
                table: "MemoryRecords",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_UserId",
                table: "Conversations",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserAccounts_Email",
                table: "UserAccounts",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserAccounts_IsOwner",
                table: "UserAccounts",
                column: "IsOwner");

            migrationBuilder.AddForeignKey(
                name: "FK_Conversations_UserAccounts_UserId",
                table: "Conversations",
                column: "UserId",
                principalTable: "UserAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_RegisteredDevices_UserAccounts_UserId",
                table: "RegisteredDevices",
                column: "UserId",
                principalTable: "UserAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Conversations_UserAccounts_UserId",
                table: "Conversations");

            migrationBuilder.DropForeignKey(
                name: "FK_RegisteredDevices_UserAccounts_UserId",
                table: "RegisteredDevices");

            migrationBuilder.DropTable(
                name: "UserAccounts");

            migrationBuilder.DropIndex(
                name: "IX_RegisteredDevices_UserId",
                table: "RegisteredDevices");

            migrationBuilder.DropIndex(
                name: "IX_MemoryRecords_UserId",
                table: "MemoryRecords");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_UserId",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "RegisteredDevices");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "MemoryRecords");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Conversations");
        }
    }
}
