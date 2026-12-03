using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookingManager.Data.Migrations
{
    /// <inheritdoc />
    public partial class ExternalChannels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                table: "Reservations",
                type: "TEXT",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ChannelImportLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Source = table.Column<int>(type: "INTEGER", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Subject = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    RawText = table.Column<string>(type: "TEXT", nullable: false),
                    Result = table.Column<int>(type: "INTEGER", nullable: false),
                    Message = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    ReservationId = table.Column<int>(type: "INTEGER", nullable: true),
                    Resolved = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChannelImportLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChannelImportLogs_Reservations_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "Reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ChannelSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Source = table.Column<int>(type: "INTEGER", nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ImportMode = table.Column<int>(type: "INTEGER", nullable: false),
                    CloseMode = table.Column<int>(type: "INTEGER", nullable: false),
                    CommissionPercent = table.Column<double>(type: "REAL", nullable: false),
                    SenderFilter = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ImapHost = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ImapPort = table.Column<int>(type: "INTEGER", nullable: false),
                    ImapUser = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ImapFolder = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    LastImportedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastErrorAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastError = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChannelSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SlotSyncTasks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Channel = table.Column<int>(type: "INTEGER", nullable: false),
                    Action = table.Column<int>(type: "INTEGER", nullable: false),
                    ReservationId = table.Column<int>(type: "INTEGER", nullable: true),
                    StartAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    StaffName = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    MenuName = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    DoneAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlotSyncTasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SlotSyncTasks_Reservations_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "Reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_Source_ExternalId",
                table: "Reservations",
                columns: new[] { "Source", "ExternalId" },
                unique: true,
                filter: "\"ExternalId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChannelImportLogs_ReceivedAt",
                table: "ChannelImportLogs",
                column: "ReceivedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ChannelImportLogs_ReservationId",
                table: "ChannelImportLogs",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_ChannelSettings_Source",
                table: "ChannelSettings",
                column: "Source",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SlotSyncTasks_ReservationId",
                table: "SlotSyncTasks",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_SlotSyncTasks_Status_StartAt",
                table: "SlotSyncTasks",
                columns: new[] { "Status", "StartAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChannelImportLogs");

            migrationBuilder.DropTable(
                name: "ChannelSettings");

            migrationBuilder.DropTable(
                name: "SlotSyncTasks");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_Source_ExternalId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                table: "Reservations");
        }
    }
}
