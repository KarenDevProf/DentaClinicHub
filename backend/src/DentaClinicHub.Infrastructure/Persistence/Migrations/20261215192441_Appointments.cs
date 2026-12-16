using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentaClinicHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Appointments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_DentalChairs_TenantId_BranchId_Id",
                schema: "dbo",
                table: "DentalChairs",
                columns: new[] { "TenantId", "BranchId", "Id" });

            migrationBuilder.CreateTable(
                name: "Appointments",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatientId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DoctorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChairId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Source = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Appointments", x => x.Id);
                    table.UniqueConstraint("AK_Appointments_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Appointments_Interval", "[StartAtUtc] < [EndAtUtc]");
                    table.ForeignKey(
                        name: "FK_Appointments_Branches_TenantId_BranchId",
                        columns: x => new { x.TenantId, x.BranchId },
                        principalSchema: "dbo",
                        principalTable: "Branches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_DentalChairs_TenantId_BranchId_ChairId",
                        columns: x => new { x.TenantId, x.BranchId, x.ChairId },
                        principalSchema: "dbo",
                        principalTable: "DentalChairs",
                        principalColumns: new[] { "TenantId", "BranchId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_Patients_TenantId_PatientId",
                        columns: x => new { x.TenantId, x.PatientId },
                        principalSchema: "dbo",
                        principalTable: "Patients",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_TenantMemberships_TenantId_DoctorId",
                        columns: x => new { x.TenantId, x.DoctorId },
                        principalSchema: "dbo",
                        principalTable: "TenantMemberships",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AppointmentServices",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppointmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentServices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppointmentServices_Appointments_TenantId_AppointmentId",
                        columns: x => new { x.TenantId, x.AppointmentId },
                        principalSchema: "dbo",
                        principalTable: "Appointments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AppointmentServices_Services_TenantId_ServiceId",
                        columns: x => new { x.TenantId, x.ServiceId },
                        principalSchema: "dbo",
                        principalTable: "Services",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AppointmentStatusHistory",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppointmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromStatus = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    ToStatus = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ChangedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentStatusHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppointmentStatusHistory_Appointments_TenantId_AppointmentId",
                        columns: x => new { x.TenantId, x.AppointmentId },
                        principalSchema: "dbo",
                        principalTable: "Appointments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_BranchId_ChairId",
                schema: "dbo",
                table: "Appointments",
                columns: new[] { "TenantId", "BranchId", "ChairId" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_BranchId_StartAtUtc",
                schema: "dbo",
                table: "Appointments",
                columns: new[] { "TenantId", "BranchId", "StartAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_ChairId_StartAtUtc",
                schema: "dbo",
                table: "Appointments",
                columns: new[] { "TenantId", "ChairId", "StartAtUtc" })
                .Annotation("SqlServer:Include", new[] { "EndAtUtc", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_DoctorId_StartAtUtc",
                schema: "dbo",
                table: "Appointments",
                columns: new[] { "TenantId", "DoctorId", "StartAtUtc" })
                .Annotation("SqlServer:Include", new[] { "EndAtUtc", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_PatientId_StartAtUtc",
                schema: "dbo",
                table: "Appointments",
                columns: new[] { "TenantId", "PatientId", "StartAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentServices_TenantId_AppointmentId_SortOrder",
                schema: "dbo",
                table: "AppointmentServices",
                columns: new[] { "TenantId", "AppointmentId", "SortOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentServices_TenantId_ServiceId",
                schema: "dbo",
                table: "AppointmentServices",
                columns: new[] { "TenantId", "ServiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentStatusHistory_TenantId_AppointmentId_ChangedAtUtc",
                schema: "dbo",
                table: "AppointmentStatusHistory",
                columns: new[] { "TenantId", "AppointmentId", "ChangedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppointmentServices",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "AppointmentStatusHistory",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Appointments",
                schema: "dbo");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_DentalChairs_TenantId_BranchId_Id",
                schema: "dbo",
                table: "DentalChairs");
        }
    }
}
