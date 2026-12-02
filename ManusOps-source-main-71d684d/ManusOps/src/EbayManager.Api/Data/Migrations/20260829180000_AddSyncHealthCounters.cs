using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260829180000_AddSyncHealthCounters")]
    public class AddSyncHealthCounters : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(name: "ConsecutiveFailures", table: "SyncCheckpoints", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<DateTimeOffset>(name: "FailureSequenceStartedAt", table: "SyncCheckpoints", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddColumn<DateTimeOffset>(name: "LastFailedAt", table: "SyncCheckpoints", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddColumn<DateTimeOffset>(name: "LastSucceededAt", table: "SyncCheckpoints", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddColumn<string>(name: "LastError", table: "SyncCheckpoints", type: "character varying(500)", maxLength: 500, nullable: true);
            migrationBuilder.CreateIndex(
                name: "IX_SyncCheckpoints_ConsecutiveFailures_LastFailedAt",
                table: "SyncCheckpoints",
                columns: new[] { "ConsecutiveFailures", "LastFailedAt" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_SyncCheckpoints_ConsecutiveFailures_LastFailedAt", table: "SyncCheckpoints");
            migrationBuilder.DropColumn(name: "ConsecutiveFailures", table: "SyncCheckpoints");
            migrationBuilder.DropColumn(name: "FailureSequenceStartedAt", table: "SyncCheckpoints");
            migrationBuilder.DropColumn(name: "LastFailedAt", table: "SyncCheckpoints");
            migrationBuilder.DropColumn(name: "LastSucceededAt", table: "SyncCheckpoints");
            migrationBuilder.DropColumn(name: "LastError", table: "SyncCheckpoints");
        }
    }
}
