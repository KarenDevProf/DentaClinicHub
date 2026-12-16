# 0005. Вход персонала: Keycloak, BFF, сессия, CSRF, MFA

Статус: принято, 15.12.2026 (задача 1.3)

## Контекст
Разделы 06 и 32 ТЗ: веб-приложения не держат токены в браузере; один .NET BFF (v2.1 §5); MFA для персонала;
приглашение и восстановление — через IdP.

## Решение
- **Keycloak** (realm `dentaclinichub`, файл `infrastructure/keycloak/realm-dentaclinichub.json`). Клиенты:
  `dentaclinichub-bff` (confidential, code + PKCE S256, добавляет audience `dentaclinichub-api`),
  `dentaclinichub-api` (только audience), `dentaclinichub-admin-api` (service account с правами manage-users —
  только для приглашений).
- **MFA обязательна**: собственный browser flow `browser-mfa` — пароль и OTP оба REQUIRED. У кого OTP нет,
  Keycloak заставляет настроить его при первом входе. Пароль: минимум 12 символов; защита от перебора включена.
- **BFF** (`DentaClinicHub.Bff`): `/bff/login`, `/bff/user`, `/bff/logout`; OIDC code flow с PKCE (и PAR, если
  сервер поддерживает). Сессия на сервере (`ITicketStore`), в браузере только непрозрачный ключ в HttpOnly Secure
  cookie SameSite=Lax. Access token обновляется refresh-токеном за минуту до истечения; refresh rotation включена
  в realm; если обновить нельзя — сессия завершается.
- **CSRF**: для изменяющих запросов BFF требует Origin из списка разрешённых (или свой) и antiforgery-токен
  (`X-CSRF-TOKEN` из `/bff/user` или поле формы для logout). Sec-Fetch-Site cross-site отклоняется.
- **Прокси** `/api/v1/**` → API: один маршрут, фиксированный адрес, методы GET/POST/PUT/PATCH/DELETE, тело до 10 МБ,
  таймаут 30 с; cookies браузера не уходят в API, BFF подставляет Bearer-токен; ответы `Cache-Control: no-store`.
- **API** проверяет подпись, issuer, audience `dentaclinichub-api` и срок токена; пользователя находит по паре
  (issuer, sub).
- **Приглашение**: `POST /api/v1/tenants/{id}/members/invitations` (право Employees.Manage) создаёт аккаунт в Keycloak
  с действиями UPDATE_PASSWORD, CONFIGURE_TOTP, VERIFY_EMAIL и шлёт письмо. Человек входит и принимает приглашение
  (`POST /api/v1/me/invitations/{tenantId}/accept`). Выдать можно только роль, все права которой есть у приглашающего
  (защита от повышения прав).

## Альтернативы
- Токены в SPA (PKCE в браузере) — запрещено ТЗ (раздел 06).
- Duende BFF — платная лицензия для коммерческого использования; своя реализация небольшая и покрыта тестами.
- Условный OTP (только для тех, кто настроил) — слабее требования «MFA для персонала».

## Как проверено
Integration test `KeycloakEndToEndTests`: настоящий Keycloak из realm-файла, вход паролем + OTP (код считается из
секрета, как в приложении-аутентификаторе), сессия BFF, вызов API через прокси, отказ без CSRF/с чужим Origin,
logout; API отклоняет токен без подписи и токен с чужим audience. Вручную в `docker compose`: вход, приглашение,
письмо пришло в Mailpit.

## Последствия и что осталось
- Перед несколькими экземплярами BFF нужен общий кеш сессий и общее хранилище ключей Data Protection.
- Вход клиентов по SMS-коду — фаза 7 (v2.1 §2.4), через расширение Keycloak.
- В production — HTTPS, имя cookie с префиксом `__Host-`, секреты клиентов из Key Vault.
