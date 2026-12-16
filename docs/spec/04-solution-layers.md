# 04. Solution, слои и инженерные правила

> **Изменено в v2.1** ([v2.1](v2.1-changes.md) §5): фазы 1–6 — только `apps/business`; `apps/marketplace` и `apps/admin` создаются в фазе 7. ТЗ хранится в `docs/spec/`.

DentaClinicHub/ backend/
```text
    src/ DentaClinicHub.Api, DentaClinicHub.Domain,
       DentaClinicHub.Application, DentaClinicHub.Infrastructure,
       DentaClinicHub.Contracts, DentaClinicHub.SharedKernel,
       DentaClinicHub.Worker (when needed), DentaClinicHub.Bff
    tests/ UnitTests, IntegrationTests, ArchitectureTests
    DentaClinicHub.sln, Directory.Build.props, Directory.Packages.props
```
frontend/
```text
    apps/
     business/          # React + Vite
     marketplace/         # Next.js (public + customer portal)
     admin/            # React + Vite
     patient-mobile/       # React Native + Expo, post-MVP
     doctor-mobile/        # React Native + Expo, post-MVP
    packages/
     ui/           # Web components / design tokens
     api-client/       # Generated from OpenAPI
     types/ validation/ localization/ auth/ utils/
    tests/e2e/          # Playwright
    package.json, pnpm-workspace.yaml, pnpm-lock.yaml, turbo.json
   infrastructure/        # Docker, deployment templates
   docs/              # Specifications + ADRs
```
CLAUDE.md, AGENTS.md, README.md, PROGRESS.md docker-compose.yml, azure-pipelines.yml

## Правила зависимостей
- Domain не зависит от EF Core, API, UI и Infrastructure. Application зависит от Domain; Infrastructure реализует interfaces Application. API — composition root. Contracts — DTO, не EF entities.

- SharedKernel — только общие примитивы; feature folders по модулям, CQRS по необходимости, без лишнего generic repository. Async/await, CancellationToken, nullable types, DI, transactions, exception handling, validation, idempotent events.

- Frontend monorepo: pnpm Workspaces + Turborepo. Генерировать API types/client из OpenAPI. Общие TS-пакеты без серверных секретов; UI web и native разделены. Не создавать пустые post-MVP приложения.
