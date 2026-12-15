# DentClinicHub

Облачная платформа для стоматологических клиник: CRM клиники (MVP-1), затем Marketplace (MVP-2).
Первый рынок — Ереван, Армения.

- ТЗ: [docs/spec/](docs/spec/README.md) (v2.0 по разделам + изменения v2.1)
- План работ: [ROADMAP.md](ROADMAP.md) · Состояние: [PROGRESS.md](PROGRESS.md) · Решения: [docs/adr/](docs/adr/)

## Что нужно

- .NET SDK 10 (версия закреплена в `global.json`)
- Docker с Docker Compose
- Node.js LTS и pnpm — понадобятся с задачи 1.4 (frontend)

## Запуск локально

```bash
cp .env.example .env          # локальные пароли только для Docker
docker compose up -d --build  # SQL Server, Keycloak, API, BFF
```

| Сервис | Адрес | Проверка |
|---|---|---|
| API | http://localhost:5100 | `/health/live`, `/health/ready`, `/api/v1/info`, `/openapi/v1.json` (Development) |
| BFF | http://localhost:5200 | `/health/live`, `/health/ready` |
| Keycloak | http://localhost:8080 | realm `dentclinichub`, консоль admin/admin |
| SQL Server | localhost,1433 | пользователь `sa`, пароль из `.env` |

`/health/live` — процесс жив. `/health/ready` — доступны SQL Server и база приложения, иначе 503.

В Development API сам применяет миграции при старте. Тестовые данные (две вымышленные клиники):

```bash
docker compose run --rm api seed-dev
```

## Команды оператора

Запускаются тем же бинарником API вместо веб-сервера:

```bash
dotnet run --project backend/src/DentClinicHub.Api -- migrate                      # применить миграции
dotnet run --project backend/src/DentClinicHub.Api -- tenants create "Название" owner@mail "Имя владельца"
dotnet run --project backend/src/DentClinicHub.Api -- seed-dev                     # только Development
```

В Docker: `docker compose run --rm api <команда>`. В production миграции — отдельный шаг деплоя, не при старте.

Новая миграция:

```bash
dotnet tool restore
dotnet ef migrations add <Name> -p backend/src/DentClinicHub.Infrastructure -s backend/src/DentClinicHub.Infrastructure -o Persistence/Migrations
```

Запуск API без Docker (нужен SQL Server из compose):

```bash
docker compose up -d sqlserver
dotnet run --project backend/src/DentClinicHub.Api
```

## Сборка и тесты

```bash
dotnet build backend/DentClinicHub.sln
dotnet test --solution backend/DentClinicHub.sln
```

Integration tests поднимают настоящий SQL Server через Testcontainers, поэтому нужен запущенный Docker.
Тесты используют Microsoft.Testing.Platform (включено в `global.json`).

## Структура

```text
backend/
  src/   Api · Application · Domain · Infrastructure · Contracts · SharedKernel · Bff
  tests/ UnitTests · IntegrationTests · ArchitectureTests
infrastructure/  Dockerfile, realm Keycloak
docs/            spec/ (ТЗ), adr/ (решения)
```

`frontend/` (pnpm + Turborepo, `apps/business`) появится в задаче 1.4.
