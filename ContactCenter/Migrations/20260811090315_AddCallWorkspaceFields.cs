using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContactCenter.Migrations
{
    /// <inheritdoc />
    public partial class AddCallWorkspaceFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AnsweredAt",
                table: "Calls",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Disposition",
                table: "Calls",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "Calls",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RingingAt",
                table: "Calls",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "Calls" SET "Status" = 'Connected' WHERE "Status" = 'InCall';
                UPDATE "Calls" SET "Status" = 'Completed' WHERE "Status" = 'Ended';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "Calls" SET "Status" = 'InCall' WHERE "Status" IN ('Connected', 'OnHold');
                UPDATE "Calls" SET "Status" = 'Ended' WHERE "Status" = 'Completed';
                """);

            migrationBuilder.DropColumn(
                name: "AnsweredAt",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "Disposition",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "RingingAt",
                table: "Calls");
        }
    }
}
