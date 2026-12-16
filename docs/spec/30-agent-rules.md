# 30. Правила работы агента и запуск проекта

> **Изменено в v2.1** ([v2.1](v2.1-changes.md) §6): постоянные правила сохраняются; работа идёт по задачам из ROADMAP.md.

Постоянные правила
- Сначала изучай CLAUDE.md, AGENTS.md, ROADMAP.md, PROGRESS.md и существующий код. Не дублируй бизнес-логику в React/Next.js или mobile; не создавай гигантские файлы и абстракции без пользы.

- Существенные решения оформляй ADR; несущественные фиксируй самостоятельно. Вопросы медицинской безопасности, закона, платежей и production data отмечай для согласования.

- Не отключай auth, authorization, validation, tenant checks; не имитируй тесты. Не используй реальные данные в AI prompts. Не выполняй destructive SQL, платные установки и cloud deploy без разрешения.

- После каждой фазы: dotnet restore/build/test; pnpm lint/typecheck/test/build, OpenAPI drift check, Playwright по scope, migrations и документация. Если инструмент недоступен, укажи причину. Не выдумывай TPS или latency.

## Как начать локально

## mkdir DentaClinicHub
cd DentaClinicHub git init claude

Передай агенту PDF v2.0 и команду: «Изучи DentaClinicHub — Product & Architecture Specification целиком, включая React, Next.js, React Native и приложения BFF. Создай документы репозитория и реализуй Phase 1 по Master Prompt. Начни с анализа окружения и создавай реальные файлы. Не переходи к следующей фазе до проверки».

## Команды для следующих итераций
Продолжение: «Изучи PROGRESS.md и ROADMAP.md. Реализуй следующую фазу: database, domain, application, API, React/Next.js UI, permissions, tests. Запусти проверки и обнови документацию».

Security review: «Проверь module boundaries, Multi-Tenancy, BOLA/IDOR, BFF/session/CSRF, tenant cache, locking, idempotency, privacy, files, audit. Исправь дефекты, добавь regression tests».

UI/Performance review: «Улучши UX, accessibility, responsive layout. Проверь bundles, Web Vitals, render performance, query plans, N+1, indexes, concurrency. Подтверди оптимизации измерениями».

## Итоговая установка
Сначала фундамент и единый календарь, затем общий поиск доступности и онлайн-запись. Marketplace — конкурентное преимущество; безопасность медицинских данных — обязательное условие.
