# 32. Next.js: SEO, BFF и безопасность веб-клиента

> **Изменено в v2.1** ([v2.1](v2.1-changes.md) §5): Next.js не держит сессию, ходит в общий .NET BFF через reverse proxy.

Public Marketplace rendering Next.js App Router: Server Components для опубликованных профилей и каталога, SSR или SSG/revalidation для относительно стабильных публичных страниц. Client Components для интерактивного поиска, карты, фильтров, выбора слота и checkout. Search/availability — динамические запросы с ограниченным TTL или no-store по требованиям свежести; окончательная проверка брони всегда на API. Инвалидация public cache при публикации/скрытии, смене цены и расписания; не выдавать скрытый профиль даже при устаревшей проекции.

## Same-origin BFF architecture
Раздельные origin для Business, Marketplace и Admin (например, business, www и admin). Vite builds обслуживаются static host/reverse proxy с маршрутами /auth и /api к ASP.NET Core BFF. Next.js server routes могут проксировать к общему BFF; определить один серверный владелец OIDC сессии на приложение. BFF валидирует сессию, хранит токены на сервере и вызывает API от имени пользователя. Не дублировать backend permissions, clinical или booking logic. Mobile обращается напрямую к API с bearer token.

## Session security
- Secure HttpOnly host-scoped cookies, корректный SameSite для OIDC flow, CSRF token на mutation и Origin validation; явный CORS allowlist только при необходимости. OIDC state/nonce/PKCE, проверка issuer, audience, expiration, signature; refresh rotation, session revocation и MFA.

- Запрет generic open proxy: allowlist API routes, methods, forwarding headers; ограничение body size и timeouts. Не доверять tenant header, role из UI или forwarded identity без проверки. SignalR — authorized same-origin endpoint/negotiation; private tenant groups только по проверенным правам.

- Не кешировать authenticated responses, patient data или BFF responses в CDN/Next.js shared cache. Cache-Control: private, no-store для чувствительных страниц; исключить приватные страницы из sitemap. Не помещать PHI в URL, analytics, browser logs, error reporting, HTML metadata или client bundle.

## SEO / accessibility
Уникальные metadata/canonical/hreflang, sitemap опубликованных страниц, robots.txt, корректные structured data и 404. Noindex не заменяет авторизацию. Проверять контраст, keyboard/focus, labels, mobile layout и локализацию en/ru/hy-AM. Не индексировать checkout и личный кабинет.
