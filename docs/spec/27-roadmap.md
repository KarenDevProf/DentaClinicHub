# 27. Roadmap: этапы реализации

> **Заменено в v2.1** ([v2.1](v2.1-changes.md) §1): новый порядок фаз 1–10 (CRM → пилот → Marketplace).

```text
  Фаза                                Результат и критерий выхода

  1. Foundation                       Backend solution, OIDC/BFF, Tenant/Membership, Global Customer,
                                      permissions, EF/SQL migrations, audit, logging, Docker, CI. pnpm monorepo,
                                      React/Vite Business и Admin, Next.js Marketplace foundation, OpenAPI client;
                                      изоляция двух клиник.

  2. Clinic & Catalog                 Клиники, филиалы, кресла, врачи, смены, услуги, глобальный каталог,
                                      public profile management.

  3. Patient & Customer               Patient CRM, customer registration/profile, verified link, authorization,
                                      базовые документы.

  4. Scheduling & Booking             React calendar, availability, resource locks, holds, статусы, concurrent
                                      integration tests.

  5. Marketplace MVP                  Next.js публичный сайт, несколько клиник, фильтры
                                      услуги/даты/цены/района/времени, booking, кабинет,
                                      moderation/settings, SSR/SEO.

  6. Clinical                         SVG Odontogram, Encounter, clinical notes/revisions, diagnosis, treatment
                                      plans, history.

  7. Billing                          Прайсы, invoices, payments, refunds, idempotency, финансовая отчётность.

  8. Commercial MVP                   Notifications, reviews, favorites, dashboards, analytics, Admin/subscriptions,
                                      localization, security, E2E, deployment docs.

  9. Advanced                         Склад, лаборатории, карта и лист ожидания, депозиты, promotions,
                                      комиссии, расширенные отчёты.

  10. Mobile                          React Native + Expo Patient/Doctor apps iOS/Android, push, mobile auth,
                                      secure storage, native tests.
```

## Пилот и приоритеты
Marketplace не переносить на этап мобильной разработки. После фазы 5 — контролируемый пилот записи на синтетических или разрешённых данных; коммерческий MVP — после фазы 8 и проверки клинических/юридических требований. Интервью с 5–10 клиниками Еревана, проверка процессов, прайсов, записи и готовности платить. Не обещать сроки без оценки команды и окружения.
