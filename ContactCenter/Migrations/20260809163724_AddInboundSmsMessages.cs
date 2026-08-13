using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContactCenter.Migrations
{
    /// <inheritdoc />
    public partial class AddInboundSmsMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InboundSmsMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalMessageId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    GsmPort = table.Column<int>(type: "integer", nullable: false),
                    Sender = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    RawContent = table.Column<string>(type: "text", nullable: true),
                    SmsCenter = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Index = table.Column<int>(type: "integer", nullable: false),
                    Total = table.Column<int>(type: "integer", nullable: false),
                    RawProviderEvent = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    IsRead = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InboundSmsMessages", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InboundSmsMessages_ExternalMessageId_Sender_ReceivedAt_Index",
                table: "InboundSmsMessages",
                columns: new[] { "ExternalMessageId", "Sender", "ReceivedAt", "Index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InboundSmsMessages_IsRead",
                table: "InboundSmsMessages",
                column: "IsRead");

            migrationBuilder.CreateIndex(
                name: "IX_InboundSmsMessages_ReceivedAt",
                table: "InboundSmsMessages",
                column: "ReceivedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InboundSmsMessages");
        }
    }
}
