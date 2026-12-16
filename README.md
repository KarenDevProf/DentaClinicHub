# DentaClinicHub

Облачная платформа для стоматологических клиник: CRM клиники (MVP-1), затем Marketplace (MVP-2).
Первый рынок — Ереван, Армения.

- ТЗ: [docs/spec/](docs/spec/README.md) (v2.0 по разделам + изменения v2.1)
- План работ: [ROADMAP.md](ROADMAP.md) · Состояние: [PROGRESS.md](PROGRESS.md) · Решения: [docs/adr/](docs/adr/)

## Что нужно

- .NET SDK 10 (версия закреплена в `global.json`)
- Docker с Docker Compose
- Node.js 22.12+ и pnpm 10 (`corepack enable`) — для frontend

## Запуск локально

```bash
cp .env.example .env          # локальные пароли только для Docker
docker compose up -d --build  # SQL Server, Keycloak, API, BFF с приложением клиники, Worker
```

| Сервис | Адрес | Проверка |
|---|---|---|
| API | http://localhost:5100 | `/health/live`, `/health/ready`, `/api/v1/info`, `/openapi/v1.json` (Development) |
| Приложение клиники (BFF) | http://localhost:5200 | интерфейс; `/health/live`, `/health/ready` |
| Worker | http://localhost:5300 | панель Hangfire `/jobs` (только superadmin); `/health/live`, `/health/ready` |
| Keycloak | http://localhost:8080 | realm `dentaclinichub`, консоль admin/admin |
| Mailpit | http://localhost:8025 | письма-приглашения из Keycloak (только для разработки) |
| Azurite | http://localhost:10000 | эмулятор Azure Blob для файлов пациентов и логотипов (ADR 0028) |
| ClamAV | только внутри compose (`clamav:3310`) | проверка загрузок на вирусы; после старта ~1 минута на загрузку сигнатур |
| SQL Server | localhost,1433 | пользователь `sa`, пароль из `.env` |

`/health/live` — процесс жив. `/health/ready` — доступны SQL Server и база приложения, иначе 503.

В Development API сам применяет миграции при старте; Worker миграции не применяет и ждёт их (ADR 0018).
Worker доставляет события Outbox и по расписанию чистит просроченные ключи идемпотентности и старые события.
Тестовые данные (две вымышленные клиники):

```bash
docker compose run --rm api seed-dev
```

## Вход (персонал)

После `seed-dev` откройте http://localhost:5200 и нажмите «Մուտք» (Войти). Тестовые
пользователи (пароль `Local-Dev-Password-1`, только для локальной разработки):

| Пользователь | Клиника и роль |
|---|---|
| owner.kentron@demo.dentaclinichub.test | Demo Dental Kentron, владелец |
| doctor.kentron@demo.dentaclinichub.test | Demo Dental Kentron, врач |
| reception.kentron@demo.dentaclinichub.test | Demo Dental Kentron, регистратор |
| owner.arabkir@demo.dentaclinichub.test | Demo Dental Arabkir, владелец |
| doctor.arabkir@demo.dentaclinichub.test | Demo Dental Arabkir, врач |
| superadmin@demo.dentaclinichub.test | без клиники; роль платформы `superadmin`: панель Hangfire http://localhost:5300/jobs |

При первом входе Keycloak попросит настроить OTP (Google Authenticator, Microsoft Authenticator и т. п.):
MFA обязательна для персонала. После входа откроется клиника (или список клиник и приглашений), меню
показывает только разделы, на которые у роли есть права. Как устроено — ADR 0005 и 0006.

## Frontend

```bash
cd frontend
pnpm install
pnpm dev                          # http://localhost:5173, запросы /bff и /api идут в BFF на :5200
pnpm lint typecheck test build    # проверки перед pull request
pnpm e2e                          # Playwright: приёмки фаз 3 и 4, smoke, первая настройка; нужен docker compose up + seed-dev
```

Для `pnpm dev` нужны Keycloak, API и BFF: `docker compose up -d`, или BFF через `dotnet run`.
Для `pnpm e2e` один раз: `pnpm --filter @dch/business exec playwright install chromium`
(или путь к своему Chromium в `PLAYWRIGHT_CHROMIUM_PATH`). Тест сам сбрасывает OTP пользователя
owner.kentron через admin API локального Keycloak, поэтому его можно запускать повторно.
Сценарий первой настройки (`e2e/firstSetup.spec.ts`) сам вызывает `docker compose run --rm api tenants create ...`
из корня репозитория (учитывает `COMPOSE_FILE`) и читает письмо-приглашение из Mailpit (`MAILPIT_URL`,
по умолчанию http://localhost:8025); каждый запуск создаёт новую вымышленную клинику.
Сценарий приёмки (`e2e/acceptance.spec.ts`, регистратор) отмечает неявку на одной из трёх прошлых записей, которые
создаёт `seed-dev`: на одной базе он проходит до трёх раз, дальше нужна свежая база (`docker compose down -v`).
Приёмка фазы 4 (`e2e/clinicalAcceptance.spec.ts`): регистратор и врач Kentron в двух окнах проводят один приём от
прибытия до завершения (анамнез, зуб, диагноз, процедура по плану, снимок с проверкой ClamAV, заметка и ревизия), затем
регистратор не видит клинических данных ни в интерфейсе, ни через API. Он запускается после остальных тестов
(проект `clinical` в `playwright.config.ts`), потому что входит под тем же регистратором, что и приёмка фазы 3.

Нагрузочный тест цели пилота (15 клиник × 100 записей в день, p95 < 500 мс, ADR 0022) входит в `dotnet test`;
отдельно с таблицей результатов: `cd backend/tests/DentaClinicHub.IntegrationTests && dotnet run -- -method "*PilotLoadTests*" -showLiveOutput`.

API-клиент генерируется из OpenAPI. После изменения API:

```bash
dotnet build backend/src/DentaClinicHub.Api   # Debug-сборка пишет frontend/packages/api-client/openapi.json
cd frontend && pnpm api:generate             # обновляет src/schema.d.ts
```

CI проверяет, что оба файла закоммичены и совпадают с API.

## Команды оператора

Запускаются тем же бинарником API вместо веб-сервера:

```bash
dotnet run --project backend/src/DentaClinicHub.Api -- migrate                      # применить миграции
dotnet run --project backend/src/DentaClinicHub.Api -- tenants create "Название" owner@mail "Имя владельца"
dotnet run --project backend/src/DentaClinicHub.Api -- seed-dev                     # только Development
```

В Docker: `docker compose run --rm api <команда>`. В production миграции — отдельный шаг деплоя, не при старте.

Ключ шифрования данных пациентов (ՀԾՀ, ADR 0011): `PatientData__EncryptionKey` — 32 байта в base64. В
`appsettings.Development.json` лежит значение только для разработки; в production ключ берётся из Key Vault,
без него API не обслуживает запросы к пациентам. Новый ключ: `openssl rand -base64 32`.

Новая миграция:

```bash
dotnet tool restore
dotnet ef migrations add <Name> -p backend/src/DentaClinicHub.Infrastructure -s backend/src/DentaClinicHub.Infrastructure -o Persistence/Migrations
```

Запуск API без Docker (нужен SQL Server из compose):

```bash
docker compose up -d sqlserver
dotnet run --project backend/src/DentaClinicHub.Api
```

## Сборка и тесты

```bash
dotnet build backend/DentaClinicHub.sln
dotnet test --solution backend/DentaClinicHub.sln
```

Integration tests поднимают настоящий SQL Server через Testcontainers, поэтому нужен запущенный Docker.
Тесты используют Microsoft.Testing.Platform (включено в `global.json`).

## Структура

```text
backend/
  src/   Api · Application · Domain · Infrastructure · Contracts · SharedKernel · Bff
  tests/ UnitTests · IntegrationTests · ArchitectureTests
frontend/
  apps/business         приложение клиники (Vite + React)
  packages/api-client   типизированный клиент API из OpenAPI
infrastructure/  Dockerfile, realm Keycloak
docs/            spec/ (ТЗ), adr/ (решения)
```
