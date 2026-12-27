using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turnora.Queue.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Counters",
                columns: table => new
                {
                    BusinessId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Zone = table.Column<string>(type: "TEXT", nullable: false),
                    Opens = table.Column<string>(type: "TEXT", nullable: false),
                    Closes = table.Column<string>(type: "TEXT", nullable: false),
                    NextSequence = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Counters", x => x.BusinessId);
                });

            migrationBuilder.CreateTable(
                name: "Receipts",
                columns: table => new
                {
                    BusinessId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ActorId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Key = table.Column<Guid>(type: "TEXT", nullable: false),
                    Operation = table.Column<string>(type: "TEXT", nullable: false),
                    Fingerprint = table.Column<string>(type: "TEXT", nullable: false),
                    Body = table.Column<string>(type: "TEXT", nullable: false),
                    ETag = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Receipts", x => new { x.BusinessId, x.ActorId, x.Operation, x.Key });
                    table.ForeignKey(
                        name: "FK_Receipts_Counters_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Counters",
                        principalColumn: "BusinessId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Visits",
                columns: table => new
                {
                    BusinessId = table.Column<Guid>(type: "TEXT", nullable: false),
                    VisitId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CustomerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OfferingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SnapshotJson = table.Column<string>(type: "TEXT", nullable: false),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    ReservedStartUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ReservedEndUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    CheckedInAt = table.Column<long>(type: "INTEGER", nullable: true),
                    CheckInSequence = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Visits", x => new { x.BusinessId, x.VisitId });
                    table.CheckConstraint("CK_VisitVersion", "Version >= 1");
                    table.ForeignKey(
                        name: "FK_Visits_Counters_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Counters",
                        principalColumn: "BusinessId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Outbox",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BusinessId = table.Column<Guid>(type: "TEXT", nullable: false),
                    VisitId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    Body = table.Column<string>(type: "TEXT", nullable: false),
                    TraceParent = table.Column<string>(type: "TEXT", nullable: true),
                    TraceState = table.Column<string>(type: "TEXT", nullable: true),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    NextAttemptAt = table.Column<long>(type: "INTEGER", nullable: false),
                    PublishedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Outbox", x => x.EventId);
                    table.ForeignKey(
                        name: "FK_Outbox_Visits_BusinessId_VisitId",
                        columns: x => new { x.BusinessId, x.VisitId },
                        principalTable: "Visits",
                        principalColumns: new[] { "BusinessId", "VisitId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VisitHistory",
                columns: table => new
                {
                    BusinessId = table.Column<Guid>(type: "TEXT", nullable: false),
                    VisitId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    Action = table.Column<string>(type: "TEXT", nullable: false),
                    ActorId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OccurredAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitHistory", x => new { x.BusinessId, x.VisitId, x.Version });
                    table.ForeignKey(
                        name: "FK_VisitHistory_Visits_BusinessId_VisitId",
                        columns: x => new { x.BusinessId, x.VisitId },
                        principalTable: "Visits",
                        principalColumns: new[] { "BusinessId", "VisitId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_BusinessId_VisitId_Version",
                table: "Outbox",
                columns: new[] { "BusinessId", "VisitId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_NextAttemptAt_EventId",
                table: "Outbox",
                columns: new[] { "NextAttemptAt", "EventId" },
                filter: "PublishedAt IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_BusinessId",
                table: "Visits",
                column: "BusinessId",
                unique: true,
                filter: "State = 'InService'");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_BusinessId_CheckInSequence",
                table: "Visits",
                columns: new[] { "BusinessId", "CheckInSequence" },
                unique: true,
                filter: "CheckInSequence IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_BusinessId_CustomerId",
                table: "Visits",
                columns: new[] { "BusinessId", "CustomerId" },
                unique: true,
                filter: "State IN ('Booked','Waiting','InService')");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_BusinessId_ReservedStartUtc",
                table: "Visits",
                columns: new[] { "BusinessId", "ReservedStartUtc" },
                unique: true,
                filter: "ReservedStartUtc IS NOT NULL AND State <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_BusinessId_State_CheckInSequence",
                table: "Visits",
                columns: new[] { "BusinessId", "State", "CheckInSequence" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Outbox");

            migrationBuilder.DropTable(
                name: "Receipts");

            migrationBuilder.DropTable(
                name: "VisitHistory");

            migrationBuilder.DropTable(
                name: "Visits");

            migrationBuilder.DropTable(
                name: "Counters");
        }
    }
}
