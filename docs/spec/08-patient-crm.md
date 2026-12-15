# 08. Patient CRM и кабинет клиента

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §2.1, §2.3, §2.7, §4): `Patient.PublicServicesNumber` (ՀԾՀ, шифруется); `PatientConsent`; поиск по имени с транслитерацией hy/lat/cyr; импорт из Excel/CSV, recall.

Tenant Patient CRM Patient: Id, TenantId, PatientNumber, FirstName, LastName, MiddleName, DateOfBirth, Gender (при обоснованной необходимости), Phone, Email, Address, PreferredLanguage, EmergencyContact, IsActive, CreatedAtUtc, UpdatedAtUtc, RowVersion.

Связанные сущности: PatientContact, PatientGuardian, MedicalHistory, Allergy, MedicalCondition, PatientMedication, PatientDocument, PatientConsent, PatientNote. Поддержать медицинский анамнез, противопоказания, лекарства, документы, источник привлечения, историю посещений и лечения, финансовый баланс, согласия.

- CRUD административных данных, архивирование, поиск по имени, телефону, номеру карты; пагинация, сортировка, фильтрация; подсказки о возможных дубликатах. Телефон и email не уникальны глобально: семья может использовать один контакт.
- Клинические записи и финансы защищены отдельными разрешениями. Нельзя физически удалять историю обычным CRUD endpoint. Связь с представителями несовершеннолетних проверяется.

## Customer Account / Patient Portal
CustomerProfile: CustomerId, IdentityUserId, FirstName, LastName, DateOfBirth при необходимости, Phone, Email, PreferredLanguage, ProfilePhoto, TimeZone, timestamps. Регистрация через OIDC, подтверждение контакта, восстановление пароля, настройки приватности, уведомлений и безопасности. Google/Apple sign-in можно добавить позже.

- Анонимно разрешены поиск и публичный каталог; подтверждённый аккаунт или безопасно подтверждённый контакт необходим для финальной записи.
- Личный кабинет: Upcoming Appointments, History, Details, Cancel/Reschedule, Rebook, Favorites, Family, Profile, Notifications, Payments, Reviews, Shared Treatment Plans, Shared Documents, Privacy/Security.
- Клиент видит собственные записи из всех клиник; данные лечения, счета и документы — только при разрешённой публикации и подтверждённой связи. ICS-экспорт записи без диагнозов и лишних персональных данных.
