using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Core.Preferences.Migrations.MySql
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "preferences_user_preferences",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Owner = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Key = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Issuer = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false),
                    Subject = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Value = table.Column<string>(type: "longtext", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_preferences_user_preferences", x => new { x.TenantId, x.Owner, x.Module, x.Key });
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_preferences_user_preferences_TenantId",
                table: "preferences_user_preferences",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_preferences_user_preferences_TenantId_Owner",
                table: "preferences_user_preferences",
                columns: new[] { "TenantId", "Owner" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "preferences_user_preferences");
        }
    }
}
