# 06. Аутентификация и разрешения

> **Изменено в v2.1** ([v2.1](v2.1-changes.md) §2.4, §5): вход клиента по телефону и SMS-коду (фаза 7); сотрудники — email + пароль + MFA; один BFF `DentaClinicHub.Bff`.

```text
  Роль                                Граница полномочий

  SuperAdmin                          Платформа, тарифы, публикации, модерация; без доступа к картам по
                                      умолчанию.

  ClinicOwner / ClinicAdmin           Настройки и сотрудники своего Tenant; медицинский доступ по
                                      отдельным правам.

  Doctor / DentalAssistant            Назначенные клинические процессы; финализация только с правом,
                                      ограниченные задачи ассистента.

  Receptionist                        Записи, контакты и административные сведения.

  Accountant /                        Финансовые операции и отчёты / склад и закупки (post-MVP).
```
InventoryManager

```text
  Customer / Patient                  Свои записи, разрешённые документы, профиль, отзывы,
                                      уполномоченные члены семьи.
```

## Авторизация
Permissions: Clinics.Read/Manage, Employees.Read/Manage, Patients.Read/Create/Update/Archive, MedicalRecords.Read/Create/Finalize, Appointments.Read/Create/Update/Cancel, Treatments.Read/Create/Update, Finance.Read/CreateInvoice/RegisterPayment/Refund, Inventory.Read/Manage, Reports.Read, Settings.Manage, Marketplace.Manage/Publish/Approve. Роли — наборы permissions; API проверяет ownership, membership и ресурс.

## Web authentication: BFF
Business/Admin: React SPA через same-origin ASP.NET Core BFF; Marketplace: Next.js server routes/BFF или общий .NET BFF через reverse proxy. OIDC Authorization Code + PKCE, server-side token/session store, HttpOnly Secure SameSite cookies, CSRF tokens и проверка Origin. Не хранить access/refresh tokens в localStorage, sessionStorage или JS-readable cookies. API проверяет issuer, audience, expiry, signature, scopes. Раздельные OIDC clients и cookie scopes; logout, revocation, MFA для staff/admin, invitation и recovery через IdP.

## Mobile authentication
React Native + Expo: Authorization Code + PKCE через системный браузер, проверенные redirect/deep links, OS secure storage, refresh rotation и отзыв сессии; не встраивать client secret. Детали web BFF — раздел 32.
