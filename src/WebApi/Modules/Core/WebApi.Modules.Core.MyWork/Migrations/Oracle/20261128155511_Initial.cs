using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Core.MyWork.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mywork_integration_inbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mywork_integration_inbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mywork_integration_outbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Envelope = table.Column<string>(type: "NVARCHAR2(2000)", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    Attempts = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastError = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mywork_integration_outbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mywork_work_items",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Module = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Title = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: false),
                    State = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    AssigneeKind = table.Column<string>(type: "NVARCHAR2(16)", maxLength: 16, nullable: true),
                    AssigneeId = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    DueAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    UnitId = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                    ChangedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Sequence = table.Column<long>(type: "NUMBER(19)", nullable: true),
                    RemovedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    Revision = table.Column<long>(type: "NUMBER(19)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mywork_work_items", x => new { x.TenantId, x.Module, x.Type, x.ItemId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_mywork_integration_inbox_ProcessedAt",
                table: "mywork_integration_inbox",
                column: "ProcessedAt");

            migrationBuilder.CreateIndex(
                name: "IX_mywork_integration_outbox_SentAt_OccurredAt",
                table: "mywork_integration_outbox",
                columns: new[] { "SentAt", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_mywork_work_items_TenantId",
                table: "mywork_work_items",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_mywork_work_items_TenantId_AssigneeKind_AssigneeId",
                table: "mywork_work_items",
                columns: new[] { "TenantId", "AssigneeKind", "AssigneeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mywork_integration_inbox");

            migrationBuilder.DropTable(
                name: "mywork_integration_outbox");

            migrationBuilder.DropTable(
                name: "mywork_work_items");
        }
    }
}
