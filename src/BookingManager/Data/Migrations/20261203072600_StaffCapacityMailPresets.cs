using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookingManager.Data.Migrations
{
    /// <inheritdoc />
    public partial class StaffCapacityMailPresets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Reservations_StartAt_Confirmed",
                table: "Reservations");

            migrationBuilder.AddColumn<string>(
                name: "Access",
                table: "ShopSettings",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ChangeDeadlineHours",
                table: "ShopSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "ShopSettings",
                type: "TEXT",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NotifyEmail",
                table: "ShopSettings",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StaffLabel",
                table: "ShopSettings",
                type: "TEXT",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Theme",
                table: "ShopSettings",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "LookupFailures",
                table: "Reservations",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LookupLockedUntil",
                table: "Reservations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PartySize",
                table: "Reservations",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReminderSentAt",
                table: "Reservations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Source",
                table: "Reservations",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "StaffId",
                table: "Reservations",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "StaffRequested",
                table: "Reservations",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "Reservations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AllowNomination",
                table: "Menus",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Capacity",
                table: "Menus",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "FixedStartTimes",
                table: "Menus",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImagePath",
                table: "Menus",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MailLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ReservationId = table.Column<int>(type: "INTEGER", nullable: true),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    To = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Subject = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Delivered = table.Column<bool>(type: "INTEGER", nullable: false),
                    Error = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MailLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MailLogs_Reservations_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "Reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Staff",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Role = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    Bio = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    Color = table.Column<string>(type: "TEXT", maxLength: 7, nullable: false),
                    OffDaysMask = table.Column<int>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Staff", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MenuStaff",
                columns: table => new
                {
                    MenusId = table.Column<int>(type: "INTEGER", nullable: false),
                    StaffId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuStaff", x => new { x.MenusId, x.StaffId });
                    table.ForeignKey(
                        name: "FK_MenuStaff_Menus_MenusId",
                        column: x => x.MenusId,
                        principalTable: "Menus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MenuStaff_Staff_StaffId",
                        column: x => x.StaffId,
                        principalTable: "Staff",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_StaffId_StartAt",
                table: "Reservations",
                columns: new[] { "StaffId", "StartAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MailLogs_CreatedAt",
                table: "MailLogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_MailLogs_ReservationId",
                table: "MailLogs",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_MenuStaff_StaffId",
                table: "MenuStaff",
                column: "StaffId");

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_Staff_StaffId",
                table: "Reservations",
                column: "StaffId",
                principalTable: "Staff",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_Staff_StaffId",
                table: "Reservations");

            migrationBuilder.DropTable(
                name: "MailLogs");

            migrationBuilder.DropTable(
                name: "MenuStaff");

            migrationBuilder.DropTable(
                name: "Staff");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_StaffId_StartAt",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "Access",
                table: "ShopSettings");

            migrationBuilder.DropColumn(
                name: "ChangeDeadlineHours",
                table: "ShopSettings");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "ShopSettings");

            migrationBuilder.DropColumn(
                name: "NotifyEmail",
                table: "ShopSettings");

            migrationBuilder.DropColumn(
                name: "StaffLabel",
                table: "ShopSettings");

            migrationBuilder.DropColumn(
                name: "Theme",
                table: "ShopSettings");

            migrationBuilder.DropColumn(
                name: "LookupFailures",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "LookupLockedUntil",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "PartySize",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ReminderSentAt",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "StaffId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "StaffRequested",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "AllowNomination",
                table: "Menus");

            migrationBuilder.DropColumn(
                name: "Capacity",
                table: "Menus");

            migrationBuilder.DropColumn(
                name: "FixedStartTimes",
                table: "Menus");

            migrationBuilder.DropColumn(
                name: "ImagePath",
                table: "Menus");

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_StartAt_Confirmed",
                table: "Reservations",
                column: "StartAt",
                unique: true,
                filter: "\"Status\" = 0");
        }
    }
}
