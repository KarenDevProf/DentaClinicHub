# 0006. Business-приложение: стек, API-клиент, раздача через BFF

Статус: принято (15.12.2026, задача 1.4)

## Контекст

Нужна оболочка CRM клиники (`apps/business`): вход, выбор клиники, меню по правам, три языка (раздел 07 ТЗ,
v2.1 §5). Должна работать через один BFF (ADR 0005), не хранить токены в браузере и не дублировать бизнес-логику.

## Решение

- `frontend/` — pnpm workspace + Turborepo. Пакеты: `apps/business` (Vite + React 19 + TypeScript),
  `packages/api-client`. Marketplace (`apps/marketplace`, Next.js) — фаза 7.
- Роутинг React Router, данные сервера — TanStack Query, переводы — i18next (hy по умолчанию, ru, en),
  стили — Tailwind CSS v4. Платных библиотек нет.
- API-клиент генерируется: Debug-сборка `DentaClinicHub.Api` пишет `frontend/packages/api-client/openapi.json`
  (Microsoft.Extensions.ApiDescription.Server), `pnpm api:generate` делает типы (openapi-typescript), запросы —
  openapi-fetch. Оба файла в git; CI пересобирает их и падает при расхождении. `{tenantId}` группы клиники
  описывается `RouteParameterTransformer`, т. к. его читает фильтр, а не обработчик.
- В production BFF отдаёт собранное приложение (`wwwroot`, образ `infrastructure/docker/bff.Dockerfile`):
  один origin для приложения, `/bff/*` и `/api/v1/*`. Неизвестные `/bff` и `/api` пути не отдают `index.html`.
  CSP `default-src 'self'`; хешированные файлы кешируются на год, `index.html` — `no-cache`.
- В разработке Vite (:5173) проксирует `/bff`, `/api`, `/signin-oidc`, `/signout-callback-oidc` в BFF,
  сохраняя Host, поэтому вход и CSRF работают так же.
- Меню и экраны скрываются по `myPermissions` из `GET /tenants/{id}`; проверка прав остаётся на сервере.
- Выход — обычная form POST с antiforgery-токеном (нужен редирект браузера в Keycloak).
- `Referrer-Policy: same-origin` вместо `no-referrer`: с `no-referrer` браузер шлёт `Origin: null` на POST того же
  сайта, и проверка CSRF отклоняла выход и все изменения. Это нашёл Playwright-тест.

## Альтернативы

- TypeScript 7: пока не поддерживается typescript-eslint (<6.1) и openapi-typescript (^5) — взят 5.9.
- Отдельный статический хостинг (Azure Static Web Apps, CDN): второй origin, нужен CORS и cookie между доменами.
  Вернёмся, если понадобится CDN; BFF тогда останется на том же домене через reverse proxy.
- Ручной клиент API или orval: ручной расходится с сервером; orval тяжелее и тянет свои шаблоны хуков.

## Проверки

- Vitest: фильтр меню, одинаковые ключи переводов hy/ru/en, сессия BFF, CSRF-заголовок на изменениях,
  экраны с подменённым API (выбор клиники, принятие приглашения, запрет раздела без права, чужая клиника).
- Integration tests BFF: SPA-fallback, заголовки, кеш, `/bff` и `/api` не отдают приложение.
- Playwright smoke на Docker-стенде: вход с OTP → меню → сотрудники клиники → смена языка → выход.
