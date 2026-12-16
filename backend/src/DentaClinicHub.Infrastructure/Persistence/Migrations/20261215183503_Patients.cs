using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentaClinicHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Patients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Patients",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatientNumber = table.Column<int>(type: "int", nullable: false),
                    FirstName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LastName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MiddleName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                    Gender = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: true),
                    Phone = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    PreferredLanguage = table.Column<string>(type: "varchar(8)", unicode: false, maxLength: 8, nullable: false),
                    EmergencyContact = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Source = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    PublicServicesNumberEncrypted = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: true),
                    IsArchived = table.Column<bool>(type: "bit", nullable: false),
                    SearchKey = table.Column<string>(type: "varchar(302)", unicode: false, maxLength: 302, nullable: false),
                    PhoneDigits = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Patients", x => x.Id);
                    table.UniqueConstraint("AK_Patients_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_Patients_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TenantCounters",
                schema: "dbo",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Value = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantCounters", x => new { x.TenantId, x.Name });
                    table.ForeignKey(
                        name: "FK_TenantCounters_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Patients_TenantId_PatientNumber",
                schema: "dbo",
                table: "Patients",
                columns: new[] { "TenantId", "PatientNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Patients_TenantId_PhoneDigits",
                schema: "dbo",
                table: "Patients",
                columns: new[] { "TenantId", "PhoneDigits" });

            migrationBuilder.CreateIndex(
                name: "IX_Patients_TenantId_SearchKey",
                schema: "dbo",
                table: "Patients",
                columns: new[] { "TenantId", "SearchKey" });

            // Existing clinics: the roles that get the new ՀԾՀ permission in new clinics get it here too.
            migrationBuilder.Sql("""
                INSERT INTO [dbo].[RolePermissions] ([TenantId], [RoleId], [Permission])
                SELECT r.[TenantId], r.[Id], 'Patients.ReadPublicServicesNumber'
                FROM [dbo].[Roles] r
                WHERE r.[IsSystem] = 1 AND r.[Code] IN ('ClinicOwner', 'ClinicAdmin', 'Receptionist', 'Accountant')
                  AND NOT EXISTS (SELECT 1 FROM [dbo].[RolePermissions] x
                                  WHERE x.[RoleId] = r.[Id] AND x.[Permission] = 'Patients.ReadPublicServicesNumber');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Patients",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "TenantCounters",
                schema: "dbo");
        }
    }
}
