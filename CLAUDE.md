# CLAUDE.md — правила для AI-агента

Проект: DentClinicHub, SaaS для стоматологических клиник. Сейчас строим CRM клиники (MVP-1); Marketplace — фаза 7.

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
  `Contracts` — только DTO, без EF entities. Правила проверяются в `tests/DentClinicHub.ArchitectureTests` —
  если тест падает, исправляй код, а не тест.
- Один BFF (`DentClinicHub.Bff`) для всех веб-приложений: OIDC + cookie + CSRF (задача 1.3). Токены в браузере не храним.
- Multi-tenancy: shared schema + `TenantId`, global query filters, проверки членства (раздел 05, задача 1.2).
- Время — UTC (`...AtUtc`), интервалы полуоткрытые `[start, end)`. Валюта — только AMD.
- Async + `CancellationToken` везде, nullable включён, предупреждения = ошибки.

## Команды

```bash
dotnet build backend/DentClinicHub.sln
dotnet test --solution backend/DentClinicHub.sln   # нужен Docker (Testcontainers)
docker compose up -d --build
```

## Перед pull request

- `dotnet build` и `dotnet test` зелёные; для frontend (с 1.4): `pnpm lint typecheck test build`.
- Обновлены `PROGRESS.md` (фактические результаты проверок), при необходимости ADR и README.
- Если инструмент недоступен — напиши в PROGRESS.md, что не проверено и почему. Не выдумывай цифры.
