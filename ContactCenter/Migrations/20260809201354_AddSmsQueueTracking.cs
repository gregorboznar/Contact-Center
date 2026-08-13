using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContactCenter.Migrations
{
    /// <inheritdoc />
    public partial class AddSmsQueueTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FinalStatusAt",
                table: "SmsMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GsmPort",
                table: "SmsMessages",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "ProviderMessageId",
                table: "SmsMessages",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SendingStartedAt",
                table: "SmsMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SentToGatewayAt",
                table: "SmsMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "SmsMessages"
                SET "SentToGatewayAt" = "CreatedAt"
                WHERE "Status" = 'Queued' AND "SentToGatewayAt" IS NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_SmsMessages_ProviderMessageId",
                table: "SmsMessages",
                column: "ProviderMessageId",
                unique: true,
                filter: "\"ProviderMessageId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SmsMessages_Status_CreatedAt",
                table: "SmsMessages",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SmsMessages_Status_SentToGatewayAt",
                table: "SmsMessages",
                columns: new[] { "Status", "SentToGatewayAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SmsMessages_ProviderMessageId",
                table: "SmsMessages");

            migrationBuilder.DropIndex(
                name: "IX_SmsMessages_Status_CreatedAt",
                table: "SmsMessages");

            migrationBuilder.DropIndex(
                name: "IX_SmsMessages_Status_SentToGatewayAt",
                table: "SmsMessages");

            migrationBuilder.DropColumn(
                name: "FinalStatusAt",
                table: "SmsMessages");

            migrationBuilder.DropColumn(
                name: "GsmPort",
                table: "SmsMessages");

            migrationBuilder.DropColumn(
                name: "ProviderMessageId",
                table: "SmsMessages");

            migrationBuilder.DropColumn(
                name: "SendingStartedAt",
                table: "SmsMessages");

            migrationBuilder.DropColumn(
                name: "SentToGatewayAt",
                table: "SmsMessages");
        }
    }
}
