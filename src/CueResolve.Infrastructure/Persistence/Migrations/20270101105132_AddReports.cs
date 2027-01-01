using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CueResolve.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Attendance",
                table: "EventCalls",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinutesLate",
                table: "EventCalls",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RehearsalReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    WorkDone = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true),
                    Notes = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true),
                    Incidents = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RehearsalReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RehearsalReports_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RehearsalReports_ScheduledEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "ScheduledEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReportNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Department = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    TaskId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReportNotes_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReportNotes_ScheduledEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "ScheduledEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReportNotes_TaskItems_TaskId",
                        column: x => x.TaskId,
                        principalTable: "TaskItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RehearsalReports_EventId",
                table: "RehearsalReports",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RehearsalReports_OrganizationId",
                table: "RehearsalReports",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_ReportNotes_EventId",
                table: "ReportNotes",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_ReportNotes_OrganizationId",
                table: "ReportNotes",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_ReportNotes_TaskId",
                table: "ReportNotes",
                column: "TaskId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RehearsalReports");

            migrationBuilder.DropTable(
                name: "ReportNotes");

            migrationBuilder.DropColumn(
                name: "Attendance",
                table: "EventCalls");

            migrationBuilder.DropColumn(
                name: "MinutesLate",
                table: "EventCalls");
        }
    }
}
