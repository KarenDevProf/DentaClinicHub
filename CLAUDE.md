# CLAUDE.md — правила для AI-агента

Проект: DentaClinicHub, SaaS для стоматологических клиник. Сейчас строим CRM клиники (MVP-1); Marketplace — фаза 7.

## С чего начинать каждую задачу

1. Прочитай `PROGRESS.md` (что сделано, что дальше) и `ROADMAP.md` (состав задачи).
2. Прочитай только нужные разделы `docs/spec/` (оглавление: `docs/spec/README.md`).
   v2.1 (`docs/spec/v2.1-changes.md`) имеет приоритет над v2.0. PDF — не источник истины.
3. Делай одну задачу из ROADMAP размером «один pull request». После неё обнови `PROGRESS.md` и остановись.
   Следующую задачу не начинай без подтверждения человека.

## Постоянные правила (раздел 30 ТЗ)

- Не дублируй бизнес-логику во frontend. Не создавай гигантские файлы и абстракции без пользы.
- Существенные решения — ADR в `docs/adr/` (причина, альтернативы, проверки). Вопросы медицинской безопасности,
  закона, платежей и production data — отмечай для согласования.
- Никогда не отключай auth, authorization, validation, tenant checks. Не имитируй тесты.
- Не используй реальные данные пациентов (ни в коде, ни в тестах, ни в промптах). Только вымышленные клиники.
- Не выполняй destructive SQL, платные установки и cloud deploy без разрешения. Не добавляй платные сервисы
  (например, FullCalendar Premium) без согласования.
- Секреты не коммитим. `.env` в `.gitignore`; в репозитории только `.env.example` с локальными dev-значениями.

## Архитектура backend (раздел 04)

- Модульный монолит, ASP.NET Core / .NET 10, SQL Server, EF Core (с задачи 1.2).
- Зависимости: `SharedKernel` ← `Domain` ← `Application` ← `Infrastructure`; `Api` — composition root.
  `Contracts` — только DTO, без EF entities. Application может использовать абстракции EF Core (`DbSet`, LINQ)
  через `IAppDbContext`, но не SqlServer-провайдер и не ASP.NET. Правила проверяются в `tests/DentaClinicHub.ArchitectureTests` —
  если тест падает, исправляй код, а не тест.
- Один BFF (`DentaClinicHub.Bff`) для всех веб-приложений (ADR 0005): OIDC + серверная сессия + CSRF. Токены в браузере
  не храним. Frontend ходит только в `/bff/*` и `/api/v1/*` того же origin; на изменяющие запросы шлёт `X-CSRF-TOKEN`
  из `/bff/user`. Realm Keycloak меняем только через `infrastructure/keycloak/realm-dentaclinichub.json` —
  тест `KeycloakEndToEndTests` импортирует именно его.
- Multi-tenancy (ADR 0004): каждая таблица с данными клиники реализует `ITenantOwned` (фильтр и защита при
  сохранении включаются автоматически); ссылки между записями клиники — составной FK `(TenantId, Id)`;
  приватные endpoints — только под группой `/api/v1/tenants/{tenantId}` с `RequirePermission(...)`.
  `IgnoreQueryFilters` не добавлять без явной причины в ревью. Чужая клиника = 404.
- Изменил модель — добавь миграцию (`dotnet ef migrations add`, см. README); тест `Migrations_match_the_model` это проверяет.
- Время — UTC (`...AtUtc`), интервалы полуоткрытые `[start, end)`. Валюта — только AMD.
- Async + `CancellationToken` везде, nullable включён, предупреждения = ошибки.

## Команды

```bash
dotnet build backend/DentaClinicHub.sln
dotnet test --solution backend/DentaClinicHub.sln   # нужен Docker (Testcontainers)
docker compose up -d --build

cd frontend && pnpm install && pnpm lint typecheck test build
pnpm api:generate        # после изменения API: сначала Debug-сборка DentaClinicHub.Api (пишет openapi.json)
pnpm e2e                 # Playwright, нужен запущенный docker compose + seed-dev
```

## Frontend (ADR 0006)

- Типы API только из `packages/api-client` (генерация из OpenAPI), руками не пишем. Изменил API — пересобери и
  закоммить `openapi.json` и `schema.d.ts`, иначе CI упадёт.
- Экран клиники — под `/t/:tenantId/...`; раздел скрывается по `myPermissions`, но сервер проверяет права сам.
- Все тексты через i18next, ключи во всех трёх файлах `hy`/`ru`/`en` (тест это проверяет). По умолчанию `hy`.
- В браузере не храним токены и данные пациентов (localStorage — только язык интерфейса).

## Перед pull request

- `dotnet build` и `dotnet test` зелёные; для frontend (с 1.4): `pnpm lint typecheck test build`.
- Обновлены `PROGRESS.md` (фактические результаты проверок), при необходимости ADR и README.
- Если инструмент недоступен — напиши в PROGRESS.md, что не проверено и почему. Не выдумывай цифры.
