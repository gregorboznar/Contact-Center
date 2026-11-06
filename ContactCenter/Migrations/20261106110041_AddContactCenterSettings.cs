using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContactCenter.Migrations
{
    /// <inheritdoc />
    public partial class AddContactCenterSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContactCenterSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    SipExtension = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DialPrefix = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    RecordingRetentionDays = table.Column<int>(type: "integer", nullable: false),
                    TranscriptionEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContactCenterSettings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContactCenterSettings");
        }
    }
}
