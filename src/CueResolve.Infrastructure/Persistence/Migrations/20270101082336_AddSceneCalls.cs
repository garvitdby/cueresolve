using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CueResolve.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSceneCalls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CallOffset",
                table: "EventCalls",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EventScenes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    LineId = table.Column<Guid>(type: "uuid", nullable: true),
                    Act = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Title = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    StartOffset = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventScenes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EventScenes_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventScenes_ScheduledEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "ScheduledEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventScenes_ScriptLines_LineId",
                        column: x => x.LineId,
                        principalTable: "ScriptLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EventScenes_EventId",
                table: "EventScenes",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_EventScenes_LineId",
                table: "EventScenes",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "IX_EventScenes_OrganizationId",
                table: "EventScenes",
                column: "OrganizationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EventScenes");

            migrationBuilder.DropColumn(
                name: "CallOffset",
                table: "EventCalls");
        }
    }
}
