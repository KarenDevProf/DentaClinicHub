using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentaClinicHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PatientRecalls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RecallIntervalMonths",
                schema: "dbo",
                table: "Services",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PatientRecalls",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LastAppointmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LastVisitAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IntervalMonths = table.Column<int>(type: "int", nullable: false),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    PostponedUntilUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastContactAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastContactByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PatientRecalls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PatientRecalls_Appointments_TenantId_LastAppointmentId",
                        columns: x => new { x.TenantId, x.LastAppointmentId },
                        principalSchema: "dbo",
                        principalTable: "Appointments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PatientRecalls_Patients_TenantId_PatientId",
                        columns: x => new { x.TenantId, x.PatientId },
                        principalSchema: "dbo",
                        principalTable: "Patients",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PatientRecalls_Services_TenantId_ServiceId",
                        columns: x => new { x.TenantId, x.ServiceId },
                        principalSchema: "dbo",
                        principalTable: "Services",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PatientRecalls_TenantId_DueAtUtc",
                schema: "dbo",
                table: "PatientRecalls",
                columns: new[] { "TenantId", "DueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PatientRecalls_TenantId_LastAppointmentId",
                schema: "dbo",
                table: "PatientRecalls",
                columns: new[] { "TenantId", "LastAppointmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_PatientRecalls_TenantId_PatientId_ServiceId",
                schema: "dbo",
                table: "PatientRecalls",
                columns: new[] { "TenantId", "PatientId", "ServiceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PatientRecalls_TenantId_ServiceId",
                schema: "dbo",
                table: "PatientRecalls",
                columns: new[] { "TenantId", "ServiceId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PatientRecalls",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "RecallIntervalMonths",
                schema: "dbo",
                table: "Services");
        }
    }
}
