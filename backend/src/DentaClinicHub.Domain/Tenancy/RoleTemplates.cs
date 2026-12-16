using static DentaClinicHub.Domain.Tenancy.Permissions;

namespace DentaClinicHub.Domain.Tenancy;

/// <summary>
/// Default roles copied into every new tenant (spec section 06). A clinic can adjust them later (phase 2).
/// Medical access is not granted to administrative roles by default.
/// </summary>
public static class RoleTemplates
{
    public const string ClinicOwner = "ClinicOwner";
    public const string ClinicAdmin = "ClinicAdmin";
    public const string Doctor = "Doctor";
    public const string DentalAssistant = "DentalAssistant";
    public const string Receptionist = "Receptionist";
    public const string Accountant = "Accountant";

    public static IReadOnlyList<RoleTemplate> All { get; } =
    [
        new(ClinicOwner, "Владелец клиники", Permissions.TenantPermissions),
        new(ClinicAdmin, "Администратор клиники",
        [
            ClinicsRead, ClinicsManage, EmployeesRead, EmployeesManage,
            PatientsRead, PatientsCreate, PatientsUpdate, PatientsArchive, PatientsReadPublicServicesNumber,
            AppointmentsRead, AppointmentsCreate, AppointmentsUpdate, AppointmentsCancel,
            TreatmentsRead, FinanceRead, ReportsRead, SettingsManage, AuditRead, MarketplaceManage,
        ]),
        new(Doctor, "Врач",
        [
            ClinicsRead, EmployeesRead, PatientsRead, PatientsCreate, PatientsUpdate,
            MedicalRecordsRead, MedicalRecordsCreate, MedicalRecordsFinalize,
            AppointmentsRead, AppointmentsCreate, AppointmentsUpdate,
            TreatmentsRead, TreatmentsCreate, TreatmentsUpdate,
        ]),
        new(DentalAssistant, "Ассистент",
        [
            ClinicsRead, PatientsRead, MedicalRecordsRead, MedicalRecordsCreate,
            AppointmentsRead, AppointmentsUpdate, TreatmentsRead,
        ]),
        new(Receptionist, "Регистратор",
        [
            ClinicsRead, EmployeesRead, PatientsRead, PatientsCreate, PatientsUpdate, PatientsReadPublicServicesNumber,
            AppointmentsRead, AppointmentsCreate, AppointmentsUpdate, AppointmentsCancel,
        ]),
        new(Accountant, "Бухгалтер",
        [
            ClinicsRead, PatientsRead, PatientsReadPublicServicesNumber,
            FinanceRead, FinanceCreateInvoice, FinanceRegisterPayment, FinanceRefund, ReportsRead,
        ]),
    ];

    public static Role CreateRole(Guid tenantId, RoleTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);

        var role = new Role(tenantId, template.Code, template.Name, isSystem: true);
        foreach (var permission in template.Permissions)
        {
            role.Grant(permission);
        }

        return role;
    }
}

public sealed record RoleTemplate(string Code, string Name, IReadOnlyList<string> Permissions);
