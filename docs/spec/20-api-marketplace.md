# 20. REST API: Marketplace и личный кабинет

> Без изменений в v2.1.

```text
  Зона / метод                        Маршруты (префикс /api/v1)

  Public GET                          /public/clinics, /public/clinics/{slug}, /public/clinics/{id}/branches, /doctors,
                                      /services (относительно профиля)

  Public GET                          /public/doctors, /public/doctors/{slug}, /public/services,
                                      /public/service-categories

  Public GET                          /public/countries, /public/cities, /public/districts, /public/search,
                                      /public/availability

  Public GET                          /public/clinics/{id}/reviews, /public/doctors/{id}/reviews

  Booking POST                        /bookings/holds; /bookings/holds/{id}/confirm

  Booking GET / DELETE                /bookings/holds/{id} (ownership/session check)

  Customer GET                        /customers/me/bookings, /customers/me/bookings/{id},
                                      /customers/me/appointments

  Customer POST                       /customers/me/bookings/{id}/cancel или /reschedule

  Customer GET / PUT                  /customers/me (profile)

  Customer GET / POST                 /customers/me/favorites, /customers/me/family-members; DELETE
                                      favorites/{id}

  Customer GET                        /customers/me/notifications, /payments, /treatment-plans, /documents
                                      (относительно /customers/me)

  Customer POST                       /customers/me/reviews; /customers/me/waiting-list (post-MVP)

  Admin                               /admin/tenants, /admin/plans, /admin/verifications, /admin/moderation,
                                      /admin/global-services, /admin/metrics
```

## Пример публичного поиска

GET /api/v1/public/search?cityId=...&globalServiceId=... &dateFrom=2027-01-10&dateTo=2027-01-10 &timeFrom=17:00&maxPrice=10000&currency=AMD &sort=earliestAvailableSlot&page=1&pageSize=20

Public API выдаёт только published data. Customer API проверяет идентичность и полномочия на каждый объект. Admin endpoints — отдельные policies и аудит. Hold confirmation возвращает booking reference, статус и безопасные сведения о приёме. Rate limiting, ограничения дат и пагинации обязательны.
