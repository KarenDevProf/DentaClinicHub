namespace DentaClinicHub.Domain.Tenancy;

/// <summary>
/// Permission catalog (spec section 06). Inventory.* is intentionally absent until phase 9 (v2.1 §3.4).
/// Marketplace.Approve is a platform (SuperAdmin) permission and is not grantable inside a tenant.
/// </summary>
public static class Permissions
{
    public const string ClinicsRead = "Clinics.Read";
    public const string ClinicsManage = "Clinics.Manage";
    public const string EmployeesRead = "Employees.Read";
    public const string EmployeesManage = "Employees.Manage";
    public const string PatientsRead = "Patients.Read";
    public const string PatientsCreate = "Patients.Create";
    public const string PatientsUpdate = "Patients.Update";
    public const string PatientsArchive = "Patients.Archive";

    /// <summary>See and change the patient's ՀԾՀ (public services number, v2.1 §2.1).</summary>
    public const string PatientsReadPublicServicesNumber = "Patients.ReadPublicServicesNumber";
    public const string MedicalRecordsRead = "MedicalRecords.Read";
    public const string MedicalRecordsCreate = "MedicalRecords.Create";
    public const string MedicalRecordsFinalize = "MedicalRecords.Finalize";
    public const string AppointmentsRead = "Appointments.Read";
    public const string AppointmentsCreate = "Appointments.Create";
    public const string AppointmentsUpdate = "Appointments.Update";
    public const string AppointmentsCancel = "Appointments.Cancel";
    public const string TreatmentsRead = "Treatments.Read";
    public const string TreatmentsCreate = "Treatments.Create";
    public const string TreatmentsUpdate = "Treatments.Update";
    public const string FinanceRead = "Finance.Read";
    public const string FinanceCreateInvoice = "Finance.CreateInvoice";
    public const string FinanceRegisterPayment = "Finance.RegisterPayment";
    public const string FinanceRefund = "Finance.Refund";
    public const string ReportsRead = "Reports.Read";
    public const string SettingsManage = "Settings.Manage";
    public const string AuditRead = "Audit.Read";
    public const string MarketplaceManage = "Marketplace.Manage";
    public const string MarketplacePublish = "Marketplace.Publish";

    /// <summary>Platform-level; held by SuperAdmin only.</summary>
    public const string MarketplaceApprove = "Marketplace.Approve";

    public static IReadOnlyList<string> TenantPermissions { get; } =
    [
        ClinicsRead, ClinicsManage, EmployeesRead, EmployeesManage,
        PatientsRead, PatientsCreate, PatientsUpdate, PatientsArchive, PatientsReadPublicServicesNumber,
        MedicalRecordsRead, MedicalRecordsCreate, MedicalRecordsFinalize,
        AppointmentsRead, AppointmentsCreate, AppointmentsUpdate, AppointmentsCancel,
        TreatmentsRead, TreatmentsCreate, TreatmentsUpdate,
        FinanceRead, FinanceCreateInvoice, FinanceRegisterPayment, FinanceRefund,
        ReportsRead, SettingsManage, AuditRead,
        MarketplaceManage, MarketplacePublish,
    ];

    private static readonly HashSet<string> TenantPermissionSet = new(TenantPermissions, StringComparer.Ordinal);

    public static bool IsTenantPermission(string permission) => TenantPermissionSet.Contains(permission);
}
