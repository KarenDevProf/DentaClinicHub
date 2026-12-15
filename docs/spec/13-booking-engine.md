# 13. Booking Engine: сценарий, состояния и блокировки

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §3.1): таблица состояний Booking/Appointment и блокировок слота.

```text
         Marketplace Web                        Patient Mobile                      Clinic Calendar
                Клиент                               Клиент                           Регистратор

                                          Unified Booking Service
                                        Availability check + resource locks

                                               SQL transaction
                                          Hold / Appointment / Outbox
```

## Состояния и сущности
BookingRequest, BookingHold, BookingResourceReservation, BookingStatusHistory, BookingCustomerDetails, BookingPolicySnapshot, BookingPriceSnapshot, BookingDeposit. Hold: CustomerId/secure session, TenantId, BranchId, DoctorId, ServiceId, reserved resources, Start/EndAtUtc, ExpiresAtUtc, Status, RowVersion. Default hold: 5 минут, настраивается. Booking statuses: Held, AwaitingPayment, PendingClinicConfirmation, Confirmed, Rejected, Expired, Cancelled. Payment и Appointment status — отдельные state machines.

## Транзакционный протокол SQL Server
- Одна логика для ручной записи, Marketplace hold, confirmation, reschedule, cancel, release, reassignment и изменений расписания, влияющих на доступность. Использовать sp_getapplock с LockOwner=Transaction; ключи ресурса scoped по Tenant и Doctor/Chair/Equipment либо verified global doctor. Получать в детерминированном порядке, проверять результат и timeout.
- В транзакции заново проверить актуальную публикацию, правила, длительность, все пересекающиеся записи и активные holds; сохранить резервацию или Appointment. При конфликте 409 SLOT_UNAVAILABLE. Не полагаться на SELECT до транзакции, RowVersion или in-memory lock.
- Истёкший hold не блокирует ресурс независимо от задержки cleanup; использовать авторитетное UTC-время БД. Confirmation проверяет ownership, срок и состояние. Для manual approval удерживать слот ограниченный срок, затем освободить при отказе/истечении.
- Перенос атомарен: блокировки старых и новых ресурсов, проверка нового интервала, сохранение; при ошибке старая запись остаётся. Idempotency-Key на критичных операциях. Ограничить holds по аккаунту/session/IP с учётом защиты от злоупотреблений.
