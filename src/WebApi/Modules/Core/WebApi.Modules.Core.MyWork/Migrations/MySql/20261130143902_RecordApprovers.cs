using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Core.MyWork.Migrations.MySql
{
    /// <inheritdoc />
    public partial class RecordApprovers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApproverExcluded",
                table: "mywork_work_items",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApproverNamed",
                table: "mywork_work_items",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "mywork_work_item_alerts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    UserId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mywork_work_item_alerts", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "mywork_work_item_approver_scopes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    Scope = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mywork_work_item_approver_scopes", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_mywork_work_item_alerts_TenantId",
                table: "mywork_work_item_alerts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_mywork_work_item_alerts_TenantId_Module_Type_ItemId",
                table: "mywork_work_item_alerts",
                columns: new[] { "TenantId", "Module", "Type", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_mywork_work_item_approver_scopes_TenantId",
                table: "mywork_work_item_approver_scopes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_mywork_work_item_approver_scopes_TenantId_Module_Type_ItemId",
                table: "mywork_work_item_approver_scopes",
                columns: new[] { "TenantId", "Module", "Type", "ItemId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mywork_work_item_alerts");

            migrationBuilder.DropTable(
                name: "mywork_work_item_approver_scopes");

            migrationBuilder.DropColumn(
                name: "ApproverExcluded",
                table: "mywork_work_items");

            migrationBuilder.DropColumn(
                name: "ApproverNamed",
                table: "mywork_work_items");
        }
    }
}
