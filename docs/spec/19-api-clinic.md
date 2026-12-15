# 19. REST API: приватная зона клиники

> Без изменений в v2.1.

Общий префикс: /api/v1/tenants/{tenantId}. Ниже относительные маршруты. Каждый запрос проверяет membership, permission, ownership и состояние ресурса. Contracts DTO не содержат EF entities.

```text
  Метод                               Endpoint / use case

  GET / POST                          /clinics, /branches, /rooms, /chairs, /employees, /doctors, /services, /price-lists

  GET / PUT                           /patients/{id}; POST /patients; GET /patients (search/pagination)

  POST                                /patients/{id}/archive

  GET                                 /patients/{id}/medical-history, /dental-chart, /appointments, /invoices

  GET / POST                          /appointments (range/filter; create)

  POST                                /appointments/{id}/confirm, /reschedule, /cancel, /arrive, /start, /complete,
                                      /no-show

  GET                                 /doctors/{id}/availability

  GET / POST                          /encounters, /treatment-plans, /invoices

  POST                                /encounters/{id}/finalize; /clinical-notes/{id}/amend;
                                      /treatment-plans/{id}/approve

  POST                                /payments, /refunds; Idempotency-Key required для критичных операций

  GET                                 /dashboard/summary; /reports; /marketplace/analytics

  GET / PUT                           /marketplace/settings; PUT /marketplace/profile

  POST                                /marketplace/publish-request, /marketplace/unpublish

  GET / POST                          /marketplace/bookings; /marketplace/bookings/{id}/approve или /reject
```

## API conventions
Версионирование, pagination limits, stable sort, UTC ISO 8601, Money DTO с валютой, ETag/If-Match или RowVersion contract. 200/201/204 success; 400 validation, 401 unauthenticated, 403 denied, 404 unavailable, 409 conflict, 412 stale version, 429 rate limit. Problem Details: code, status, safe message, traceId; не возвращать stacktrace, SQL errors, secrets или PII. 404 для чужих ресурсов, где это предотвращает раскрытие существования. Swagger/OpenAPI и API contract tests.
