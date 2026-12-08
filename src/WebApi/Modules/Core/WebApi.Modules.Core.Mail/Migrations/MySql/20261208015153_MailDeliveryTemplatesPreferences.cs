using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Core.Mail.Migrations.MySql
{
    /// <inheritdoc />
    public partial class MailDeliveryTemplatesPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccentColor",
                table: "mail_settings",
                type: "varchar(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Footer",
                table: "mail_settings",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Essential",
                table: "mail_messages",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ProviderId",
                table: "mail_messages",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReportedAt",
                table: "mail_messages",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServerResponse",
                table: "mail_messages",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "mail_opt_outs",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    UserId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mail_opt_outs", x => new { x.TenantId, x.UserId, x.Kind });
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "mail_suppressions",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Address = table.Column<string>(type: "varchar(320)", maxLength: 320, nullable: false),
                    Reason = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    Detail = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    MessageId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mail_suppressions", x => new { x.TenantId, x.Address });
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "mail_templates",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Language = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    Subject = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    Intro = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mail_templates", x => new { x.TenantId, x.Kind, x.Language });
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_mail_messages_TenantId_UserId_Kind",
                table: "mail_messages",
                columns: new[] { "TenantId", "UserId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_mail_opt_outs_TenantId",
                table: "mail_opt_outs",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_mail_suppressions_TenantId",
                table: "mail_suppressions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_mail_templates_TenantId",
                table: "mail_templates",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mail_opt_outs");

            migrationBuilder.DropTable(
                name: "mail_suppressions");

            migrationBuilder.DropTable(
                name: "mail_templates");

            migrationBuilder.DropIndex(
                name: "IX_mail_messages_TenantId_UserId_Kind",
                table: "mail_messages");

            migrationBuilder.DropColumn(
                name: "AccentColor",
                table: "mail_settings");

            migrationBuilder.DropColumn(
                name: "Footer",
                table: "mail_settings");

            migrationBuilder.DropColumn(
                name: "Essential",
                table: "mail_messages");

            migrationBuilder.DropColumn(
                name: "ProviderId",
                table: "mail_messages");

            migrationBuilder.DropColumn(
                name: "ReportedAt",
                table: "mail_messages");

            migrationBuilder.DropColumn(
                name: "ServerResponse",
                table: "mail_messages");
        }
    }
}
