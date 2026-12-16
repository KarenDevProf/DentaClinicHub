# Architecture Decision Records

Формат: контекст, решение, альтернативы, последствия, как проверено. Номер не переиспользуется;
отменённое решение получает статус «заменено» со ссылкой на новое.

| № | Решение | Статус |
|---|---|---|
| [0001](0001-spec-in-repository.md) | ТЗ хранится в репозитории по разделам | принято |
| [0002](0002-ci-github-actions.md) | CI на GitHub Actions | принято |
| [0003](0003-hosting-region.md) | Регион хостинга | предложено |
| [0004](0004-tenant-isolation.md) | Изоляция клиник (multi-tenancy) | принято |
| [0005](0005-web-authentication-bff.md) | Вход персонала: Keycloak, BFF, сессия, CSRF, MFA | принято |
| [0006](0006-business-frontend.md) | Business-приложение: стек, API-клиент, раздача через BFF | принято |
| [0007](0007-clinic-branches-hours.md) | Клиника, филиалы и часы работы | принято |
| [0008](0008-staff-access-and-profiles.md) | Сотрудники: доступ, роли и профиль | принято |
| [0009](0009-doctor-schedules.md) | Расписание врачей | принято |
| [0010](0010-service-catalog-prices.md) | Справочник услуг и цены | принято |
| [0011](0011-patient-card-search-encryption.md) | Карточка пациента: номер, поиск на трёх алфавитах, шифрование ՀԾՀ | принято |
| [0012](0012-patient-guardians-consents-notes.md) | Представители, согласия и заметки пациента | принято |
| [0013](0013-booking-engine.md) | Booking Engine: создание записи | принято |
| [0014](0014-appointment-lifecycle.md) | Жизненный цикл приёма | принято |
| [0015](0015-calendar-component.md) | Календарь клиники: компонент и данные сетки | принято |
| [0016](0016-calendar-actions-weak-network.md) | Действия в календаре и работа при плохом интернете | принято |
| [0017](0017-free-slots-and-series.md) | Свободное время и серийные записи | принято |
| [0018](0018-worker-outbox-hangfire.md) | Worker, Outbox и Hangfire | принято |
| [0019](0019-recall.md) | Повторные визиты (recall) | принято |
| [0020](0020-data-import.md) | Импорт пациентов и прайса из Excel/CSV | принято |
| [0021](0021-appointment-import.md) | Импорт будущих записей | принято |
| [0022](0022-pilot-load-check.md) | Нагрузочная проверка цели пилота | принято |
