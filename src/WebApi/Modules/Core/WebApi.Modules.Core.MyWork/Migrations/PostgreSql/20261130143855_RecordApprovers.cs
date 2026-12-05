using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Core.MyWork.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class RecordApprovers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApproverExcluded",
                schema: "mywork",
                table: "work_items",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApproverNamed",
                schema: "mywork",
                table: "work_items",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "work_item_alerts",
                schema: "mywork",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UserId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_item_alerts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "work_item_approver_scopes",
                schema: "mywork",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    Scope = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_item_approver_scopes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_item_alerts_TenantId",
                schema: "mywork",
                table: "work_item_alerts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_work_item_alerts_TenantId_Module_Type_ItemId",
                schema: "mywork",
                table: "work_item_alerts",
                columns: new[] { "TenantId", "Module", "Type", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_work_item_approver_scopes_TenantId",
                schema: "mywork",
                table: "work_item_approver_scopes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_work_item_approver_scopes_TenantId_Module_Type_ItemId",
                schema: "mywork",
                table: "work_item_approver_scopes",
                columns: new[] { "TenantId", "Module", "Type", "ItemId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "work_item_alerts",
                schema: "mywork");

            migrationBuilder.DropTable(
                name: "work_item_approver_scopes",
                schema: "mywork");

            migrationBuilder.DropColumn(
                name: "ApproverExcluded",
                schema: "mywork",
                table: "work_items");

            migrationBuilder.DropColumn(
                name: "ApproverNamed",
                schema: "mywork",
                table: "work_items");
        }
    }
}
