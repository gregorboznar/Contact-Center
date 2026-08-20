using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContactCenter.Migrations
{
    /// <inheritdoc />
    public partial class AddCallRecordingFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AsteriskUniqueId",
                table: "Calls",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecordingEndedAt",
                table: "Calls",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecordingFileName",
                table: "Calls",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecordingStartedAt",
                table: "Calls",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Calls_AsteriskUniqueId",
                table: "Calls",
                column: "AsteriskUniqueId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Calls_AsteriskUniqueId",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "AsteriskUniqueId",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "RecordingEndedAt",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "RecordingFileName",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "RecordingStartedAt",
                table: "Calls");
        }
    }
}
