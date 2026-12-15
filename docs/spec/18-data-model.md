# 18. Данные: основные таблицы и ограничения

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §2): новые сущности `FiscalReceipt`, `FiscalReceiptItem`, `PatientConsent`, поля кодов услуг и ՀԾՀ.

```text
  Модуль                              Основные таблицы / агрегаты

  Tenancy / Identity                  Tenants, TenantSettings, TenantMemberships, Users, Roles, Permissions,
                                      RolePermissions, UserRoles.

  Clinics / Employees                 Clinics, Branches, Rooms, DentalChairs, Employees, Doctors, Specializations,
                                      DoctorSchedules, Absences.

  Patient CRM / Customers             Patients, PatientContacts, Guardians, MedicalHistories, Allergies, Conditions,
                                      Medications, Consents, CustomerAccounts, CustomerProfiles,
                                      CustomerPatientLinks, FamilyMembers, GuardianAuthorizations.

  Scheduling / Booking                Appointments, AppointmentServices, StatusHistory, BookingRequests,
                                      BookingHolds, ResourceReservations, BookingPolicySnapshots,
                                      BookingPriceSnapshots.

  Dental / Clinical                   DentalCharts, Teeth, Findings, ToothSurfaces, ToothHistory, Encounters,
                                      ClinicalNotes, ClinicalNoteRevisions, Diagnoses, TreatmentPlans,
                                      TreatmentPlanItems, Procedures.

  Catalog / Marketplace               Services, Categories, PriceLists, GlobalServices, GlobalServiceTranslations,
                                      ClinicServiceMappings, MarketplaceOfferings, PublicProfiles, PublicPhotos,
                                      BookingSettings, PublishedAvailability, SearchProjections.

  Finance / Files                     Invoices, InvoiceItems, Payments, PaymentAllocations, Refunds, Expenses,
                                      FileAttachments, PatientDocuments.

  Engagement / Admin                  Reviews, ReviewResponses, Favorites, WaitingListSubscriptions, Notifications,
                                      Plans, Subscriptions, Verifications, AuditLogs, OutboxMessages,
                                      IdempotencyRecords.
```

## Database conventions
PK/FK, tenant-aware composite FK, индексы, unique constraints, RowVersion, UTC, явная precision, контролируемые миграции. Не применять cascade delete к медицинским и финансовым данным по умолчанию; архивирование, отмена или revision вместо механического soft delete. Индексы: TenantId+PatientNumber, TenantId+Phone; TenantId+Branch/Doctor/Chair+StartAtUtc; TenantId+PatientId+CreatedAtUtc; TenantId+InvoiceNumber; TenantId+PaymentReference. Оптимизировать по query plans, AsNoTracking и projections. Не запускать migrations бесконтрольно при старте нескольких production instances.
