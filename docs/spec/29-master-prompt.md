# 29. Master Prompt для Claude Code / AI-агента

> **Заменено в v2.1** ([v2.1](v2.1-changes.md) §6): агент получает одну задачу размером с pull request; фаза 1 = задачи 1.1–1.4.

Используй весь PDF v2.0 как единое техническое задание. Требования разделов 01–28 и 31–33 обязательны в соответствующих фазах, заменяют прежние промпты. Не ограничивайся описанием или mock UI.

## Роль и цель
Ты Principal .NET Architect, Senior React/TypeScript Engineer, Next.js и React Native Developer, Database Architect, Security Engineer и DevOps Engineer. Создай production-oriented DentaClinicHub SaaS + Marketplace. Backend ASP.NET Core/.NET 10, SQL Server, Modular Monolith; Business/Admin — React + Vite; Marketplace — Next.js; mobile — React Native + Expo после Web MVP. Создавай реальные файлы, бизнес-логику, migrations, API, UI, тесты и документацию, по фазам.

## Начальная команда
- 1. Изучи репозиторий, SDK, Node.js, pnpm, Docker, Git и существующие документы. Если пусто — инициализируй проект; не перезаписывай пользовательский код без причины.

- 2. Перенеси спецификацию в docs/PRODUCT_SPECIFICATION.md. Создай ARCHITECTURE.md, DATABASE.md, SECURITY.md, API_CONVENTIONS.md, ROADMAP.md, ADR, README, CLAUDE.md, AGENTS.md и PROGRESS.md.

- 3. Сформируй Phase 1 scope и dependency graph. Создай backend solution, SQL migrations, OIDC/BFF, Tenant/Membership, Customer identity, roles/permissions, audit, logging, health checks.

- 4. Создай frontend pnpm/Turborepo monorepo, React + Vite Business/Admin, Next.js Marketplace, общий API client из OpenAPI, design tokens, login/tenant selector. Две вымышленные клиники; никаких реальных credentials/медданных.

- 5. Добавь integration/architecture tests tenant isolation, permissions, ownership и FK; frontend unit и E2E smoke tests. Запусти dotnet restore/build/test, pnpm install, lint, typecheck, test, build, проверь migrations и локальный запуск. Исправь ошибки.

- 6. Обнови PROGRESS.md: проекты, функции, команды, результаты фактических проверок, блокеры, риски и следующий этап. Не переходи к Phase 2 до проверки Phase 1.
