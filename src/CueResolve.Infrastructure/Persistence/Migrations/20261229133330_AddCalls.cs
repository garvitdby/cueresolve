using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CueResolve.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCalls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "OverriddenConflicts",
                table: "ScheduledEvents",
                type: "text[]",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OverrideReason",
                table: "ScheduledEvents",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EventCalls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContactId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventCalls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EventCalls_Contacts_ContactId",
                        column: x => x.ContactId,
                        principalTable: "Contacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventCalls_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventCalls_ScheduledEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "ScheduledEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Unavailabilities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContactId = table.Column<Guid>(type: "uuid", nullable: false),
                    FirstDay = table.Column<DateOnly>(type: "date", nullable: false),
                    LastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    StartTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    EndTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    Weekdays = table.Column<int[]>(type: "integer[]", nullable: false),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Unavailabilities", x => x.Id);
                    table.CheckConstraint("CK_Unavailabilities_Days", "\"LastDay\" >= \"FirstDay\"");
                    table.CheckConstraint("CK_Unavailabilities_Times", "(\"StartTime\" IS NULL) = (\"EndTime\" IS NULL) AND (\"StartTime\" IS NULL OR \"EndTime\" > \"StartTime\")");
                    table.ForeignKey(
                        name: "FK_Unavailabilities_Contacts_ContactId",
                        column: x => x.ContactId,
                        principalTable: "Contacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Unavailabilities_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EventCalls_ContactId",
                table: "EventCalls",
                column: "ContactId");

            migrationBuilder.CreateIndex(
                name: "IX_EventCalls_EventId_ContactId",
                table: "EventCalls",
                columns: new[] { "EventId", "ContactId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventCalls_OrganizationId",
                table: "EventCalls",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_Unavailabilities_ContactId",
                table: "Unavailabilities",
                column: "ContactId");

            migrationBuilder.CreateIndex(
                name: "IX_Unavailabilities_OrganizationId",
                table: "Unavailabilities",
                column: "OrganizationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EventCalls");

            migrationBuilder.DropTable(
                name: "Unavailabilities");

            migrationBuilder.DropColumn(
                name: "OverriddenConflicts",
                table: "ScheduledEvents");

            migrationBuilder.DropColumn(
                name: "OverrideReason",
                table: "ScheduledEvents");
        }
    }
}
