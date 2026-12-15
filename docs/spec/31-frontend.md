# 31. Frontend: компоненты, состояние и API-клиент

> Без изменений в v2.1.

Структура приложений

## apps/business/src/ и apps/admin/src/
app/ (router, providers, layout), features/, entities/, shared/ apps/marketplace/src/ app/ (routes, layouts, server/client components), features/, shared/ packages/ ui/ api-client/ types/ validation/ localization/ auth/ utils/

```text
  Задача                              Стандарт реализации

  Навигация / компоненты              React Router в Vite; Next.js App Router в Marketplace; Tailwind, shadcn/ui,
                                      Lucide, доступные dialogs и forms.

  Server state                        TanStack Query: keys включают tenant/branch/user scope, pagination,
                                      cancellation, invalidation, ограниченные retries. Не повторять mutation без
                                      идемпотентности.

  Client state                        Zustand только для UI state (filters, preferences); URL search params для
                                      shareable фильтров, не для медицинских данных.

  Forms / tables                      React Hook Form + Zod; TanStack Table с server-side sorting/pagination; API
                                      остаётся источником validation.

  Calendar / dental chart             FullCalendar или лицензированная альтернатива; SVG tooth/surface
                                      components, keyboard navigation, real-time invalidation SignalR. Backend
                                      authoritative.

  Maps / analytics                    MapLibre GL JS с разрешённым tile/geocoding provider и attribution;
                                      Recharts; permission-aware metrics.
```

## Контракт API и производительность
OpenAPI — источник истины. Генерировать TypeScript types и client (например, openapi-typescript + openapi-fetch или Orval); один выбранный генератор, проверка drift в CI. Browser client вызывает same-origin BFF, native client — API с access token. Общая обработка Problem Details, 401/403, 409 SLOT_UNAVAILABLE, 412, 429; AbortSignal, traceId, Idempotency-Key. Не генерировать дублирующие ручные DTO.

Lazy-load тяжёлых календарей/карт, debounce поиска, отмена устаревших запросов, ограничение данных в таблицах, virtualize при необходимости. Не кешировать PHI в persisted stores, service workers или browser storage. При смене tenant/logout очищать query cache и UI state; не переиспользовать ответы других контекстов. Измерять Web Vitals, bundle и response latency.
