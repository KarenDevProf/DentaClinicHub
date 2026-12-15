# 25. Тестирование: обязательные сценарии

> Без изменений в v2.1.

```text
  Область                             Минимальные проверки

  Tenancy / Auth                      A не читает, не изменяет и не удаляет B; cross-tenant FK, private files, SignalR,
                                      Worker context, roles/permissions, Customer ownership, patient linking, family
                                      access.

  Public catalog                      Draft/Unpublished/Suspended не видны или не бронируются; disabled
                                      booking, несколько Tenant, no private data.

  Availability                        60 минут не помещаются в 30; перерывы, отпуска, кресла, буферы,
                                      timezone/DST, цена выбранной услуги, границы интервалов, stale
                                      projection.

  Booking concurrency                 Два клиента и регистратор — одна бронь; active/expired hold;
                                      confirmation/rejection/timeout; повторный ключ; перенос атомарен; отмена
                                      обновляет доступность.

  Clinical                            Patient CRUD/search, зубная история и поверхности, treatment plan lifecycle,
                                      finalization/revision, права на документы и записи.

  Finance                             Invoice totals, partial payment, concurrent duplicate payment, refund bounds,
                                      price snapshot, repeated procedure event; duplicate webhook/late payment
                                      post-MVP.

  Engagement                          Verified review после completed visit, moderation, deduplication, reminder
                                      после переноса/отмены не отправляется; alert не гарантирует бронь.

  Infrastructure                      Outbox retry/replay, audit, quarantine, backup restore, migration smoke,
                                      health, no secrets/PII in logs.

  Frontend / BFF                      Vitest + React Testing Library: фильтры, формы, permissions UI,
                                      calendar/odontogram. Playwright: Business, Marketplace, Admin, auth/CSRF,
                                      409, tenant switch, no private cache.
```

## Test strategy
Unit — инварианты и state machines; integration — настоящий SQL Server через Testcontainers, FK, transactions, applock, concurrent calls (не EF InMemory); architecture — границы слоёв/модулей. Playwright — реальные сквозные flows. Load tests: dataset, concurrency, SLO, p95/p99, SQL latency, errors, booking conflicts, projection lag. Frontend: performance budgets, accessibility, mobile viewport; mobile native tests post-MVP. Не заявлять тесты пройденными без фактического запуска; документировать блокеры.
