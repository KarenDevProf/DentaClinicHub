# 03. Технологический стек и окружения

> **Изменено в v2.1** ([v2.1](v2.1-changes.md) §5): один .NET BFF; Keycloak и в production; календарь с бесплатным видом по ресурсам вместо FullCalendar Premium; SignalR/Redis не вводятся до пилота; CI в этом репозитории — GitHub Actions (см. docs/adr/0002).

```text
  Компонент                           Решение

  Backend / runtime                   ASP.NET Core Web API, C#, .NET 10 LTS; совместимые стабильные пакеты.

  Business / Admin                    React + TypeScript + Vite; React Router; Tailwind CSS, shadcn/ui.

  Marketplace                         Next.js (React + TypeScript, App Router), SSR/SSG для публичного контента,
                                      динамический поиск.

  Mobile (post-MVP)                   React Native + Expo, TypeScript; iOS / Android; общий REST API.

  Frontend data / UI                  TanStack Query/Table, Zustand, React Hook Form + Zod, SVG, FullCalendar,
                                      Recharts, i18next, MapLibre GL JS.

  Database / ORM                      SQL Server / Azure SQL, EF Core, Code First, Fluent API, migrations.

  Identity                            OIDC/OAuth 2.0 provider; Keycloak в локальном Docker; Web BFF, mobile
                                      PKCE.

  Jobs / real-time                    Hangfire, Transactional Outbox, SignalR; Redis при доказанной нужде.

  Storage / secrets                   IFileStorage, local/Azurite, private Azure Blob Storage, Key Vault.

  Observability / API                 Serilog, OpenTelemetry, App Insights; OpenAPI, Swagger UI, Problem Details,
                                      FluentValidation или эквивалент.

  Tests                               xUnit, SQL Server Testcontainers, architecture tests; Vitest, React Testing
                                      Library, Playwright, load tests.

  CI/CD / hosting                     Docker Compose, Azure DevOps, Azure App Service; Node.js LTS, pnpm,
                                      Turborepo.
```

## Правила выбора и окружения
Проверить совместимость SDK/пакетов, закрепить версии и lockfile, проверить лицензии (особенно resource views FullCalendar и map tiles). Не добавлять платные сервисы без согласования. Dev/test/staging — изолированные БД, синтетические клиники, dev notification sink; production — managed identity где возможно, private storage, backups, monitoring. Не создавать облачные ресурсы автоматически.
