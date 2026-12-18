using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Identity.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class UserProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowSelfNameEdit",
                schema: "identity",
                table: "Tenants",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "PhoneNumber",
                schema: "identity",
                table: "TenantProfiles",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SharePhone",
                schema: "identity",
                table: "TenantProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Language",
                schema: "identity",
                table: "AspNetUsers",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowSelfNameEdit",
                schema: "identity",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "PhoneNumber",
                schema: "identity",
                table: "TenantProfiles");

            migrationBuilder.DropColumn(
                name: "SharePhone",
                schema: "identity",
                table: "TenantProfiles");

            migrationBuilder.DropColumn(
                name: "Language",
                schema: "identity",
                table: "AspNetUsers");
        }
    }
}
