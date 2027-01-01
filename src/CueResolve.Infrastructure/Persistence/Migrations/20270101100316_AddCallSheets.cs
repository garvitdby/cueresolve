using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CueResolve.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCallSheets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RepliedAt",
                table: "EventCalls",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reply",
                table: "EventCalls",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CallSheetLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CallSheetLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CallSheetLinks_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CallSheetLinks_ScheduledEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "ScheduledEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CallSheetLinks_EventId",
                table: "CallSheetLinks",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_CallSheetLinks_OrganizationId",
                table: "CallSheetLinks",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_CallSheetLinks_TokenHash",
                table: "CallSheetLinks",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CallSheetLinks");

            migrationBuilder.DropColumn(
                name: "RepliedAt",
                table: "EventCalls");

            migrationBuilder.DropColumn(
                name: "Reply",
                table: "EventCalls");
        }
    }
}
