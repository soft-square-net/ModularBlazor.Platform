using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Core.Mail.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class MailDeliveryTemplatesPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccentColor",
                schema: "mail",
                table: "settings",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Footer",
                schema: "mail",
                table: "settings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Essential",
                schema: "mail",
                table: "messages",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ProviderId",
                schema: "mail",
                table: "messages",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReportedAt",
                schema: "mail",
                table: "messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServerResponse",
                schema: "mail",
                table: "messages",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "opt_outs",
                schema: "mail",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UserId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opt_outs", x => new { x.TenantId, x.UserId, x.Kind });
                });

            migrationBuilder.CreateTable(
                name: "suppressions",
                schema: "mail",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Address = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    Reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suppressions", x => new { x.TenantId, x.Address });
                });

            migrationBuilder.CreateTable(
                name: "templates",
                schema: "mail",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Intro = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_templates", x => new { x.TenantId, x.Kind, x.Language });
                });

            migrationBuilder.CreateIndex(
                name: "IX_messages_TenantId_UserId_Kind",
                schema: "mail",
                table: "messages",
                columns: new[] { "TenantId", "UserId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_opt_outs_TenantId",
                schema: "mail",
                table: "opt_outs",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_suppressions_TenantId",
                schema: "mail",
                table: "suppressions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_templates_TenantId",
                schema: "mail",
                table: "templates",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "opt_outs",
                schema: "mail");

            migrationBuilder.DropTable(
                name: "suppressions",
                schema: "mail");

            migrationBuilder.DropTable(
                name: "templates",
                schema: "mail");

            migrationBuilder.DropIndex(
                name: "IX_messages_TenantId_UserId_Kind",
                schema: "mail",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "AccentColor",
                schema: "mail",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "Footer",
                schema: "mail",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "Essential",
                schema: "mail",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "ProviderId",
                schema: "mail",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "ReportedAt",
                schema: "mail",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "ServerResponse",
                schema: "mail",
                table: "messages");
        }
    }
}
