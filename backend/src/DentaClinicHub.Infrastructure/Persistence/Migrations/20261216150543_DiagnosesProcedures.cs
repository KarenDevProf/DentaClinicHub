using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentaClinicHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DiagnosesProcedures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChartCondition",
                schema: "dbo",
                table: "Services",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Diagnoses",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tooth = table.Column<int>(type: "int", nullable: true),
                    ProtectedContent = table.Column<string>(type: "varchar(max)", unicode: false, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    WithdrawnAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    WithdrawnByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    WithdrawnReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Diagnoses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Diagnoses_Encounters_TenantId_EncounterId",
                        columns: x => new { x.TenantId, x.EncounterId },
                        principalSchema: "dbo",
                        principalTable: "Encounters",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Diagnoses_Patients_TenantId_PatientId",
                        columns: x => new { x.TenantId, x.PatientId },
                        principalSchema: "dbo",
                        principalTable: "Patients",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Procedures",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DoctorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tooth = table.Column<int>(type: "int", nullable: true),
                    Surfaces = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    PerformedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PerformedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    VoidedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VoidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VoidReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Procedures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Procedures_Encounters_TenantId_EncounterId",
                        columns: x => new { x.TenantId, x.EncounterId },
                        principalSchema: "dbo",
                        principalTable: "Encounters",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Procedures_Patients_TenantId_PatientId",
                        columns: x => new { x.TenantId, x.PatientId },
                        principalSchema: "dbo",
                        principalTable: "Patients",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Procedures_Services_TenantId_ServiceId",
                        columns: x => new { x.TenantId, x.ServiceId },
                        principalSchema: "dbo",
                        principalTable: "Services",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Procedures_TenantMemberships_TenantId_DoctorId",
                        columns: x => new { x.TenantId, x.DoctorId },
                        principalSchema: "dbo",
                        principalTable: "TenantMemberships",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Diagnoses_TenantId_EncounterId",
                schema: "dbo",
                table: "Diagnoses",
                columns: new[] { "TenantId", "EncounterId" });

            migrationBuilder.CreateIndex(
                name: "IX_Diagnoses_TenantId_PatientId",
                schema: "dbo",
                table: "Diagnoses",
                columns: new[] { "TenantId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_Procedures_TenantId_DoctorId",
                schema: "dbo",
                table: "Procedures",
                columns: new[] { "TenantId", "DoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Procedures_TenantId_EncounterId",
                schema: "dbo",
                table: "Procedures",
                columns: new[] { "TenantId", "EncounterId" });

            migrationBuilder.CreateIndex(
                name: "IX_Procedures_TenantId_PatientId_PerformedAtUtc",
                schema: "dbo",
                table: "Procedures",
                columns: new[] { "TenantId", "PatientId", "PerformedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Procedures_TenantId_ServiceId",
                schema: "dbo",
                table: "Procedures",
                columns: new[] { "TenantId", "ServiceId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Diagnoses",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Procedures",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "ChartCondition",
                schema: "dbo",
                table: "Services");
        }
    }
}
