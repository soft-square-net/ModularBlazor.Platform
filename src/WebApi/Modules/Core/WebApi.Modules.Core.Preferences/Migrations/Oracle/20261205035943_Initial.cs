using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Core.Preferences.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "preferences_user_preferences",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Owner = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Key = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Issuer = table.Column<string>(type: "NVARCHAR2(300)", maxLength: 300, nullable: false),
                    Subject = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Value = table.Column<string>(type: "NCLOB", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_preferences_user_preferences", x => new { x.TenantId, x.Owner, x.Module, x.Key });
                });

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
