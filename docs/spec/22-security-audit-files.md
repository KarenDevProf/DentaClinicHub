# 22. Безопасность, аудит и медицинские файлы

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §2.3): медданные — особая категория по закону РА; регион хостинга выбирается ADR после проверки юриста.

Security baseline HTTPS, secure cookies, MFA, least privilege, tenant isolation, ownership checks, CSRF, XSS/CSP, SQL injection prevention, rate limits, input validation, dependency scanning, encryption in transit/at rest, secret management, access revocation. Threat model для BOLA/IDOR, cross-tenant leakage, account takeover, patient linking, family access, hold abuse, scraping, fake reviews, fraud, document upload. Не отключать security checks ради сборки.

## File management
IFileStorage, private Blob Storage, local/Azurite для dev. Metadata: FileId, TenantId, OriginalFileName, StorageKey, ContentType, Size, UploadedBy, CreatedAtUtc, RelatedEntity, ScanStatus. Allowlist форматов, лимиты, проверка содержимого, безопасный object key, malware scanning и quarantine. Не хранить Base64 в бизнес-таблицах и не публиковать постоянные ссылки. Доступ к каждому объекту после authorization; временные signed URLs с коротким сроком и минимальными правами. Публичные фото отделены от медицинских файлов.

## Audit trail
Append-only для обычных пользователей/сервисов, отдельные права, защита от изменений. AuditEventId, TenantId, UserId, Action, EntityType, EntityId, TimestampUtc, CorrelationId, Result, Reason. События: входы, доступ к медкарте, создание/исправление/финализация записей, назначения, платежи, права, экспорт, скачивание, административные операции. Не копировать медицинские payloads в AuditLog; версии хранятся в специальном защищённом хранилище.

## Privacy and operations
Не логировать токены, пароли, данные карт, медицинские заметки и полные payloads. Только синтетические данные в dev/test/AI prompts. Политики retention, consent, export, corrections, deletion restrictions, incident response, backup/restore, data residency. Проверить применимое законодательство, врачебную тайну, рекламу, лицензию и договоры с клиниками. Не заявлять GDPR/HIPAA compliance без проверки. SuperAdmin не получает скрытого доступа к клиническим данным; исключительный доступ отдельно обосновывается, ограничивается и аудируется.
