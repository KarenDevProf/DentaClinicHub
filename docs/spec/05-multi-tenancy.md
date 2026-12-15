# 05. Multi-Tenancy и глобальная идентичность

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §3.2): Appointment без PatientId допустим только при BookingSource = Marketplace.

```text
                                        Global Customer Account
                                             Verified identity

              Tenant A                        Tenant B                        Tenant C
            Patient Record                   Patient Record                  Patient Record

        Private clinical data            Private clinical data           Private clinical data
```

## Tenant isolation
Tenant — независимая организация, которой принадлежат Clinic, Branch, Employee, Patient, Appointment, Invoice и другие приватные сущности. Shared database/shared schema с TenantId, tenant-aware FK и unique constraints. При необходимости выделять схемы или БД позже.

- TenantContext scoped; route/header/body TenantId проверяется через активное членство и разрешения. Запрет чтения, записи, скачивания, поиска и связей с чужим TenantId.
- EF Core global query filters плюс application authorization, проверки FK и SaveChanges. Не отключать фильтры для публичного поиска; использовать отдельные public projections с узкими привилегиями.
- Ключи кеша, storage paths, SignalR groups, задания Worker и Outbox содержат tenant scope. Background jobs получают проверенный контекст, не используют контекст предыдущего запроса.

## Global Customer vs Patient
GlobalIdentity (issuer + subject) связывается с CustomerAccount и/или EmployeeMembership. CustomerAccount глобален; PatientRecord принадлежит одной клинике. CustomerPatientLink связывает подтверждённый аккаунт с конкретной картой и объёмом разрешённого доступа. Совпадение телефона, имени или email не является достаточным доказательством личности. Существование чужой карты не раскрывается. Подтверждение связи выполняется безопасным процессом с клиникой и аудируется.

Сотрудник может быть клиентом, но эти контексты авторизации разделены. Семейные связи не дают автоматического доступа к медицинским данным взрослых родственников; для детей требуется подтверждение полномочий представителя.
