# PROGRESS

## Текущее состояние

Фаза 1, задача **1.2 «Tenancy и данные»** — выполнена, ждёт проверки человеком. Следующая — 1.3 «Аутентификация».

## 1.2 Tenancy и данные (15.12.2026)

Сделано:
- Domain: `Tenant`, `User` (глобальный, связь с IdP по issuer+sub), `TenantMembership`, `Role`, `RolePermission`,
  `MembershipRole` (таблица UserRoles), каталог `Permissions` (раздел 06 без Inventory.*), шаблоны ролей
  `RoleTemplates` (владелец, администратор, врач, ассистент, регистратор, бухгалтер).
- Platform: `AuditLogEntry` (append-only, без значений полей), `OutboxMessage`, `IdempotencyRecord` (уникален в клинике).
- EF Core 10 + SQL Server: `AppDbContext`, миграция `InitialTenancy`, global query filters для всех `ITenantOwned`,
  защита при сохранении, автоматический аудит, составные FK `(TenantId, Id)`, RowVersion.
- `TenantContext`, `TenantAccessService`, `TenantProvisioningService` (клиника + роли + владелец + outbox-событие).
- API: JWT Bearer (настройка Keycloak — в 1.3), `/api/v1/me/tenants`, `/api/v1/tenants/{id}`, `/members`, `/roles`,
  `/audit-log`; чужая клиника = 404, нет права = 403; Problem Details для ошибок.
- CLI в бинарнике API: `migrate`, `tenants create`, `seed-dev` (две вымышленные клиники).
- ADR 0004 «Изоляция клиник».

Фактические проверки:
- `dotnet build` — без ошибок и предупреждений.
- `dotnet test` — 50 из 50: unit 14, architecture 6, integration 30 (SQL Server 2022 в Testcontainers).
  Изоляция проверена на двух клиниках: API (404 на все маршруты чужой клиники, 401/403, отключённое членство,
  врач в двух клиниках), данные (фильтры для каждой таблицы, без контекста — пусто, запрет записи в чужую клинику,
  FK в базе отвергает роль чужой клиники, аудит только на добавление), миграции совпадают с моделью.
- `docker compose up`: API применил миграцию, `/health/ready` 200; `seed-dev` создал две клиники, в AuditLogs 24 записи.

Не сделано в этой задаче (по плану):
- Вход через Keycloak, BFF, приглашения, MFA — задача 1.3. Пока API принимает JWT, но клиентов в realm нет,
  поэтому вручную вызвать API можно только из тестов.
- Обработка Outbox (Worker) и middleware Idempotency-Key — фаза 3; таблицы уже есть.

Риски:
- Хранить ли данные вне Армении — ждёт юриста (ADR 0003).

## 1.1 Документы и каркас (15.12.2026)

Сделано:
- ТЗ v2.0 перенесено в `docs/spec/` — 33 файла по разделам, у затронутых разделов пометка об изменениях v2.1;
  документ v2.1 целиком — `docs/spec/v2.1-changes.md`. Текст извлечён из PDF автоматически: схемы и таблицы
  сохранены как текстовые блоки, при сомнении сверяйтесь с PDF.
- Backend solution `backend/DentClinicHub.sln` (.NET 10): Api, Application, Domain, Infrastructure, Contracts,
  SharedKernel, Bff; Central Package Management, warnings as errors.
- API: Serilog, Problem Details, OpenAPI (Development), `/health/live`, `/health/ready` (SQL Server), `/api/v1/info`.
- BFF: каркас с health checks (OIDC/cookie/CSRF — задача 1.3).
- Тесты: UnitTests (TenantId), ArchitectureTests (6 правил зависимостей слоёв), IntegrationTests (health API и BFF,
  в том числе с настоящим SQL Server через Testcontainers).
- `docker-compose.yml`: SQL Server 2022, Keycloak 26.4 (realm `dentclinichub` импортируется при старте), API, BFF.
- CI: `.github/workflows/ci.yml` — restore, build, test; сборка Docker-образов API и BFF; проверка compose.
- CLAUDE.md, AGENTS.md, ROADMAP.md, README.md, ADR 0001–0003.

Фактические проверки:
- `dotnet build -c Release` — без ошибок и предупреждений.
- `dotnet test` — 15 из 15 зелёные (Testcontainers SQL Server 2022).
- `docker compose up`: SQL Server и Keycloak healthy; API `/health/live` 200, `/health/ready` 200,
  `/api/v1/info` 200; BFF `/health/ready` 200; Keycloak отдаёт OIDC discovery realm `dentclinichub`.
  Образы API/BFF в среде разработки агента собраны из `dotnet publish` на хосте, потому что прокси этой среды
  не пропускает NuGet изнутри `docker build`. Сборка по `infrastructure/docker/backend.Dockerfile` проверяется в CI.

Решения:
- CI на GitHub Actions вместо Azure DevOps — ADR 0002.
- `/health/ready` пока проверяет сервер SQL (база `master`): база приложения появится с миграциями в 1.2,
  тогда проверка расширяется.
- Worker не создан: по v2.1 он нужен с фазы 3.

Риски и открытые вопросы:
- Регион хостинга — ADR 0003 в статусе «предложено», ждёт юриста.
- Keycloak 26.4 закреплён по тегу minor-версии; обновлять осознанно.

## Как продолжить

«Изучи PROGRESS.md, ROADMAP.md и нужные разделы docs/spec/. Выполни задачу 1.3: Keycloak realm, BFF, API,
permissions, tests. Запусти проверки, обнови документацию и остановись.»
