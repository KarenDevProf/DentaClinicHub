# 26. DevOps, эксплуатация и качество

> **Изменено в v2.1** ([v2.1](v2.1-changes.md) §5, §3.4): CI — build и test с фазы 1; нефункциональные цели пилота; Hangfire + Worker с фазы 3.

Development / delivery Dockerfiles для API/BFF/Worker, Next.js Node server и Vite static builds (reverse proxy). Docker Compose: SQL Server, OIDC, API, BFF, Business, Marketplace, Admin, dev storage/sink. Node LTS + pnpm lockfile; .gitignore, .editorconfig, .env.example без secrets, health/live и health/ready, README с командами и migrations. Vite dev proxy сохраняет same-origin API. Не публиковать secrets в VITE_* или NEXT_PUBLIC_*.

## Azure DevOps CI/CD
Backend: dotnet restore/build/test, migration validation, dependency/security scan. Frontend: pnpm install --frozen-lockfile, lint, typecheck, unit tests, OpenAPI generation/check, production builds. Затем Playwright на реальных тестовых сервисах, vulnerability scanning, publish/docker build, контролируемая migration, deploy только после approval. Не выполнять destructive commands и не создавать платные ресурсы без разрешения.

## Production architecture
Azure App Service / контейнеры для API, BFF и Next.js SSR; Vite static hosting за same-origin gateway/BFF. Azure SQL, private Blob Storage, Key Vault, App Insights; раздельные среды, managed identity где возможно, network access restrictions, backup/restore. Миграции отдельным этапом. Rollback/roll-forward, schema/API compatibility, RPO/RTO/SLO после согласования. Для BFF session/token store при нескольких экземплярах — защищённое распределённое хранилище.

## Observability and performance
Structured logs, correlation IDs, traces, metrics, health. p95/p99, errors, database CPU/locks, booking conflict rate, Outbox lag, job/storage failures; frontend Web Vitals, JS bundle size, API latency. Без медицинских payloads/PII. Stateless API, distributed-safe concurrency, pagination, projections, AsNoTracking, indexes/query plans. Redis при необходимости, tenant-aware cache invalidation; SignalR scale-out и authorization groups.

## Documentation artifacts
PRODUCT_SPECIFICATION.md, ARCHITECTURE.md, DATABASE.md, SECURITY.md, API_CONVENTIONS.md, ROADMAP.md, README.md, AGENTS.md, CLAUDE.md, PROGRESS.md, docs/adr/. ADR: module boundaries, BFF/OIDC, frontend monorepo, public cache, tenancy, customer link, availability projection/locking, global services, file storage, idempotency, audit. Фиксировать причины, альтернативы и фактические проверки.
