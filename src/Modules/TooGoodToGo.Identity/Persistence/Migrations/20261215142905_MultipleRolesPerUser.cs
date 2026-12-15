using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TooGoodToGo.Identity.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MultipleRolesPerUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "user_roles",
                schema: "identity",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_roles", x => new { x.UserId, x.Role });
                    table.ForeignKey(
                        name: "FK_user_roles_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_Role",
                schema: "identity",
                table: "user_roles",
                column: "Role");

            // Keep the role every existing user had.
            migrationBuilder.Sql("""
                INSERT INTO identity.user_roles ("UserId", "Role", "CreatedAt")
                SELECT "Id", "Role", "CreatedAt" FROM identity.users;
                """);

            migrationBuilder.DropColumn(
                name: "Role",
                schema: "identity",
                table: "users");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Role",
                schema: "identity",
                table: "users",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Buyer");

            // A single column holds one role: keep the oldest one.
            migrationBuilder.Sql("""
                UPDATE identity.users u SET "Role" = r."Role"
                FROM (SELECT DISTINCT ON ("UserId") "UserId", "Role"
                      FROM identity.user_roles ORDER BY "UserId", "CreatedAt") r
                WHERE r."UserId" = u."Id";
                """);

            migrationBuilder.DropTable(
                name: "user_roles",
                schema: "identity");
        }
    }
}
