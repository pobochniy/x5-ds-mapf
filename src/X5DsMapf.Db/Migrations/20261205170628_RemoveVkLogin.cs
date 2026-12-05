using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace X5DsMapf.Db.Migrations
{
    /// <inheritdoc />
    public partial class RemoveVkLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_vk_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "vk_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "vk_linked_at_utc",
                table: "users");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "vk_id",
                table: "users",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "vk_linked_at_utc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_vk_id",
                table: "users",
                column: "vk_id",
                unique: true);
        }
    }
}
