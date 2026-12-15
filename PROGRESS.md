# PROGRESS

## Текущее состояние

Фаза 1, задача **1.1 «Документы и каркас»** — выполнена, ждёт проверки человеком. Следующая — 1.2 «Tenancy и данные».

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

«Изучи PROGRESS.md, ROADMAP.md и нужные разделы docs/spec/. Выполни задачу 1.2: database, domain, application,
API, permissions, tests. Запусти проверки, обнови документацию и остановись.»
