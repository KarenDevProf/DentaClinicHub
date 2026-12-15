# 17. Отзывы, избранное и коммуникации

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §2.5): каналы Viber → SMS через `INotificationChannel`, шаблоны hy/ru/en без диагнозов.

Reviews and ratings Review, ReviewRating, ReviewResponse, ReviewReport, ReviewModeration, ClinicRatingProjection, DoctorRatingProjection. Один verified review на Completed Appointment, ownership проверяется. Отдельные оценки врача и клиники, общая оценка, чистота, пунктуальность, коммуникация, текст, история правок, ответ клиники. Статусы Pending, Published, Hidden, Rejected. Клиника не удаляет негативные отзывы самостоятельно; Admin модерирует по прозрачным правилам. Не публиковать диагнозы или данные третьих лиц. Рейтинг рассчитывается только по допустимым опубликованным отзывам; не накручивать и не связывать его с рекламой.

## Favorites and availability alerts
FavoriteClinic, FavoriteDoctor, SavedSearch, WaitingListSubscription, AvailabilityAlert. Клиент сохраняет поиск по городу/району, услуге, врачу, клинике, датам, времени и цене; уведомляется о появлении подходящего слота. Отмена приёма инвалидирует доступность. Уведомление не гарантирует бронь; при клике повторная проверка. Expiration, unsubscribe, deduplication, лимиты уведомлений.

## Notifications / Worker
Email, SMS, in-app и в будущем push/WhatsApp через provider abstractions. Notification, NotificationTemplate, NotificationHistory, DeliveryAttempt, Preferences. Шаблоны en/ru/hy, статусы, retry с backoff, failed-message storage и контролируемый replay. Транзакционный Outbox; worker проверяет актуальную версию записи, чтобы не отправлять напоминания после отмены/переноса. Dev sink исключает рассылку реальным пациентам.

Сценарии: подтверждение, перенос, отмена, напоминание до приёма, появление времени, профилактическое напоминание по согласованным предпочтениям. Не включать диагнозы, лечение и чувствительные сведения в SMS/email/push; минимальный текст и ссылка на защищённую страницу. Учитывать язык, часовой пояс, согласия и настройки канала.
