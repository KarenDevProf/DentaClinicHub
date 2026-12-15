# PROGRESS

## Текущее состояние

Фаза 2, задача **2.5 «Услуги и прайс»** — выполнена, ждёт проверки человеком. Следующая — 2.6 «Первая настройка и приёмка фазы».

## 2.5 Услуги и прайс (15.12.2026)

Сделано:
- `ServiceCategory` (10 стандартных при создании клиники и миграцией для существующих, плюс свои), `DentalService`
  (длительность, `ClassificationCode`, `HealthServiceCode`, архив), `ServiceDoctor` (врач и его длительность),
  `ServicePrice` (цена клиники или филиала с датой начала; строки не меняются — это и есть история).
  Миграция `ServiceCatalog`. ADR 0010.
- Правила: длительность 5–480 мин шагом 5; названия уникальны; категорию с активными услугами не архивировать;
  цена — целые драмы, только AMD, не задним числом, удалить можно только будущую; услугу оказывают только врачи
  клиники. Новые коды: `hasActiveServices`, `alreadyEffective`.
- API: `/service-categories` (GET, POST, PUT, archive/restore), `/services` (GET, POST, PUT, archive/restore),
  `PUT /services/{id}/doctors`, `GET/POST /services/{id}/prices`, `DELETE /services/{id}/prices/{priceId}`.
  Чтение `Clinics.Read`, изменения `Clinics.Manage`.
- Интерфейс: вкладка «Услуги и цены» в разделе «Клиника»: список по категориям с ценой, карточка услуги
  (поля, коды для чека, архив), цены клиники и филиалов, новая цена с датой, история, врачи услуги.
- `seed-dev`: в Kentron 3 услуги с ценами, врач оказывает две.

Фактические проверки:
- `dotnet build` — без ошибок и предупреждений. `dotnet test` — 142 из 142 (unit 54, architecture 6,
  integration 82). Новое: 10 unit, 4 integration (`CatalogApiTests`), 2 маршрута в тесте изоляции.
- `pnpm lint typecheck test build` — без ошибок; Vitest 30 из 30 (api-client 2, business 28).
- Docker (свежая база, миграции, `seed-dev`) + Playwright smoke 1 из 1, теперь с проверкой списка услуг и цены.

Открыто: какой классификатор кодов услуг нужен в чеке и откуда брать коды системы здравоохранения — бухгалтер
(поля уже есть, формат свободный).

## 2.4 Расписание врачей (15.12.2026)

Сделано:
- `DoctorShift` — недельные смены врача по филиалам в местном времени филиала; `DoctorScheduleException` —
  отпуск, больничный, внешняя занятость (без подробностей), обучение, другое; хранятся в UTC. Миграция
  `DoctorSchedules`. ADR 0009.
- Правила: до 4 периодов в день, без пересечений даже в разных филиалах, в пределах часов работы филиала,
  только в отмеченных в профиле филиалах, только для врачей; исключения не пересекаются, до года, у внешней
  занятости нет комментария. Новые коды: `outsideOpeningHours`, `notAssigned`, `notDoctor`, `hasShifts`.
- API: `GET/PUT /members/{id}/schedule`, `GET/POST /members/{id}/schedule-exceptions` (местное время клиники на
  входе, UTC и местное на выходе), `DELETE /members/{id}/schedule-exceptions/{exceptionId}`. Смены —
  `Employees.Manage`; исключения — `Employees.Manage` или сам врач.
- Изменение 2.3: профиль сотрудника меняется с `Employees.Manage` без проверки «все права сотрудника» (иначе
  администратор не мог настроить врача). Роли и доступ — как раньше.
- Интерфейс: на карточке врача блоки «Рабочие часы врача» (неделя, выбор филиала, если их несколько) и
  «Отпуска и отсутствие» (список, добавление, удаление). Тексты на hy/ru/en.
- `seed-dev`: врач Kentron работает пн/ср/пт 09:00–18:00, есть одна внешняя занятость.

Фактические проверки:
- `dotnet build` — без ошибок и предупреждений. `dotnet test` — 126 из 126 (unit 44, architecture 6,
  integration 76). Новое: 7 unit, 4 integration (`DoctorScheduleApiTests`); тест 2.3 про администратора обновлён.
- `pnpm lint typecheck test build` — без ошибок; Vitest 27 из 27 (api-client 2, business 25).
- Docker (свежая база, миграции, `seed-dev`) + Playwright smoke 1 из 1, теперь с проверкой смен и внешней
  занятости врача.

## 2.3 Сотрудники и роли (15.12.2026)

Сделано:
- Профиль сотрудника `Employee` (один на членство): рабочий телефон, должность, филиалы (`EmployeeBranches`),
  для врача — специализации из фиксированного списка и цвет в календаре. Миграция `Staff`. ADR 0008.
- Членство: смена ролей целиком, отключение и возврат доступа (отключение приглашения = отмена).
- Правила на сервере: менять можно только того, чьи права есть у тебя полностью (админ не трогает владельца),
  выдавать только свои права; в клинике всегда есть активный владелец (код `lastOwner`); свой доступ отключить
  нельзя (`self`). Отключённый теряет доступ на следующем же запросе.
- API: `GET /members/{id}`, `PUT /members/{id}/roles`, `POST /members/{id}/disable|enable`,
  `PUT /members/{id}/profile`, `GET /specializations`. Чтение `Employees.Read`, изменения `Employees.Manage`.
  Ответ содержит `isDoctor`, `isSelf`, `canManage` — интерфейс не повторяет правила.
- Интерфейс: раздел «Сотрудники» — переведённые роли и статусы, кнопка «Пригласить сотрудника» (email, имя,
  роли); карточка сотрудника: «Доступ и роли» и «Профиль», для врача — специализации и цвет. Названия ролей и
  специализаций на hy/ru/en. Без права или без всех прав сотрудника — только просмотр.
- `seed-dev`: у врача Kentron заполнен профиль (филиал, терапия и эндодонтия, цвет).

Фактические проверки:
- `dotnet build` — без ошибок и предупреждений. `dotnet test` — 115 из 115 (unit 37, architecture 6,
  integration 72). Новое: 5 unit, 6 integration (`StaffApiTests`) и `/specializations` в списке маршрутов
  изоляции; новые таблицы — в общих тестах изоляции.
- `pnpm lint typecheck test build` — без ошибок; Vitest 26 из 26 (api-client 2, business 24), новые 3 теста
  раздела «Сотрудники».
- Docker (свежая база, миграции, `seed-dev`) + Playwright smoke 1 из 1, теперь с открытием профиля врача.

Не сделано в этой задаче (по плану позже): фото сотрудника (нужно хранилище файлов), сотрудники без входа в
систему (см. ADR 0008), редактирование состава прав ролей.

## 2.2 Кабинеты и кресла (15.12.2026)

Сделано:
- `Room` (филиал, название, тип: лечебный/хирургический/рентген/другой, порядок, архив) и `DentalChair`
  (кабинет, филиал, название, порядок, архив). Миграция `RoomsAndChairs`; составной FK гарантирует, что кресло и
  его кабинет в одном филиале и одной клинике. Названия уникальны в филиале.
- Правила: кабинет с активными креслами не архивируется; в архивный кабинет/филиал нельзя добавить; кресло не
  возвращается из архива, пока кабинет в архиве. Коды ошибок `archived`, `hasActiveChairs`, `duplicate`.
- API: `GET/POST /branches/{id}/rooms`, `PUT /branches/{id}/rooms/order`, `PUT /rooms/{id}`,
  `POST /rooms/{id}/archive|restore`, `POST /rooms/{id}/chairs`, `PUT /rooms/{id}/chairs/order`, `PUT /chairs/{id}`,
  `POST /chairs/{id}/archive|restore`. Чтение `Clinics.Read`, изменения `Clinics.Manage`.
- Интерфейс: на странице филиала блок «Кабинеты и кресла»: добавление, переименование, тип, порядок стрелками,
  архив; без права — только просмотр.
- `seed-dev`: в Kentron 3 кабинета и 3 кресла. ADR 0007 дополнен.

Фактические проверки:
- `dotnet build` — без ошибок и предупреждений. `dotnet test` — 103 из 103 (unit 32, architecture 6,
  integration 65). Новое: 2 unit, 6 integration (порядок, уникальность, архив, права, 404 для кабинетов и кресел
  чужой клиники, FK в базе отвергает кресло с «чужим» филиалом); новые таблицы — в общих тестах изоляции.
- `pnpm lint typecheck test build` — без ошибок; Vitest 23 из 23 (api-client 2, business 21).
- Docker (свежая база, миграции, `seed-dev`) + Playwright smoke 1 из 1, теперь с проверкой кресел филиала.

## 2.1 Клиника и филиалы (15.12.2026)

Сделано:
- Реквизиты клиники в `Tenant`: юр. название, ՀՎՀՀ (8 цифр), номер госрегистрации, телефон, email, сайт,
  адрес, город, язык документов (hy/ru/en). `GET/PUT /tenants/{id}/clinic`.
- `Branch`: название, адрес, город, телефон, часовой пояс, архив; часы работы по дням недели в местном времени
  (до 4 периодов в день, перерывы, выходные) — JSON-колонка. Первый филиал создаётся вместе с клиникой
  (миграция `ClinicsAndBranches` добавляет его и существующим клиникам). Последний активный филиал не архивируется.
  `GET/POST /branches`, `GET/PUT /branches/{id}`, `POST /branches/{id}/archive|restore`.
- `ClosureDay`: праздник или нерабочий день для всей клиники или филиала, без дублей.
  `GET /closure-days?from&to`, `POST /closure-days`, `DELETE /closure-days/{id}`.
- Права: чтение `Clinics.Read`, изменения `Clinics.Manage`. Ошибки проверки отдают `field` и `code`.
- Интерфейс: раздел «Клиника» (вместо заглушки «Настройки») с вкладками «Реквизиты», «Филиалы» (список и
  редактор недельного расписания), «Нерабочие дни» (по годам); без права `Clinics.Manage` — только просмотр.
  Названия дней недели переведены в i18n (не зависят от ICU браузера).
- `seed-dev`: у Demo Dental Kentron заполнен филиал, часы с обедом и праздник 1 января 2027; Arabkir — пустой,
  для проверки настройки с нуля.
- ADR 0007.

Фактические проверки:
- `dotnet build` — без ошибок и предупреждений. `dotnet test` — 95 из 95 (unit 30, architecture 6,
  integration 59). Новое: 14 unit (часы работы, реквизиты), 10 integration (API клиники, права, изоляция),
  3 маршрута добавлены в проверку «чужая клиника = 404», новые таблицы попали в общие тесты изоляции.
- `pnpm lint typecheck test build` — без ошибок; Vitest 19 из 19 (api-client 2, business 17).
- Docker (`down -v`, свежая база, миграции при старте, `seed-dev`) + Playwright smoke 1 из 1: вход → меню с
  «Կլինիկա» → сохранение ՀՎՀՀ → филиал с часами 09:00–13:00 → смена языка → выход.

Не сделано / заметки:
- Поля времени в браузере показываются в формате ОС (в тестовом браузере — AM/PM); значения хранятся в 24 ч.
- Логотип клиники — в фазе 4 (нужно хранилище файлов).
- Одновременное редактирование одной записи двумя людьми: последнее сохранение побеждает (RowVersion есть,
  проверку версии в API добавим, когда появятся частые правки — календарь).

## 1.4 Business-оболочка (15.12.2026)

Сделано:
- `frontend/`: pnpm workspace + Turborepo; `apps/business` (Vite 8, React 19, TypeScript 5.9, React Router,
  TanStack Query, i18next, Tailwind 4); ESLint, Vitest, Playwright.
- `packages/api-client`: `openapi.json` пишется Debug-сборкой API, типы — openapi-typescript, запросы — openapi-fetch,
  заголовок `X-CSRF-TOKEN` на изменяющих запросах. В API: `RouteParameterTransformer` (описывает `{tenantId}`),
  строка подключения к БД читается лениво (иначе генерация OpenAPI при сборке не работала).
- Экраны: вход (через BFF), список клиник и приглашений с принятием, оболочка клиники (название, смена клиники,
  язык hy/ru/en, имя, выход), меню по `myPermissions`; «Сотрудники» и «Журнал действий» — реальные данные,
  остальные разделы — заглушки с номером фазы; раздел без права по прямой ссылке закрыт; чужая клиника = «не найдена».
- BFF отдаёт приложение (`wwwroot`, SPA-fallback, CSP, кеш); новый `infrastructure/docker/bff.Dockerfile`
  (сборка frontend + BFF), compose использует его. Vite dev-сервер проксирует BFF.
- Исправлено: `Referrer-Policy: no-referrer` → `same-origin` (иначе браузер шлёт `Origin: null`, и проверка CSRF
  отклоняла выход и изменения из браузера).
- CI: job `frontend` (проверка расхождения OpenAPI, lint, typecheck, test, build), сборка образа BFF с
  приложением, job `e2e` (Docker-стенд + seed-dev + Playwright).
- ADR 0006.

Фактические проверки:
- `pnpm lint typecheck test build` — без ошибок; Vitest 14 из 14 (api-client 2, business 12).
- `dotnet build` — без ошибок и предупреждений. `dotnet test` — 68 из 68 (unit 16, architecture 6,
  integration 46; новые 6 — раздача приложения из BFF).
- Playwright smoke — 1 из 1, дважды подряд, против `docker compose` на :5200: вход owner.kentron паролем и OTP →
  открывается Demo Dental Kentron → в меню разделы по правам → «Сотрудники» показывает только своих → смена
  языка → выход, `/bff/user` 401. Тот же тест прошёл через Vite dev-сервер (:5173).
- Повторная генерация API-клиента не меняет файлы.

Не проверено в среде агента:
- Сборка `bff.Dockerfile` (node-этап и NuGet): прокси среды не пропускает загрузки изнутри `docker build`.
  Образ для проверки собран из `dotnet publish` + `pnpm build` на хосте; сам Dockerfile проверяет CI.
- Job `e2e` в CI запускается впервые в этом PR.

Не сделано (по плану):
- Дизайн-система и макеты экранов — по мере фаз 2–5. Армянские тексты стоит вычитать носителю языка.
- Названия ролей показываются кодами (`ClinicOwner`); переводы ролей — в фазе 2 вместе с управлением сотрудниками.

Риски:
- Сессии BFF в памяти (как в 1.3).

## 1.3 Аутентификация (15.12.2026)

Сделано:
- Keycloak realm: клиенты BFF / API (audience) / admin-api (приглашения), обязательная MFA (flow `browser-mfa`:
  пароль + OTP), политика паролей, защита от перебора, refresh rotation, SMTP на Mailpit, 5 тестовых пользователей.
- API: проверка JWT (подпись, issuer, audience `dentclinichub-api`, срок).
- BFF: `/bff/login`, `/bff/user` (+ CSRF-токен), `/bff/logout` (RP-initiated logout); серверная сессия;
  обновление токенов; CSRF (Origin + antiforgery); прокси `/api/v1/**` с ограничениями; security-заголовки.
- Приглашения: `POST /tenants/{id}/members/invitations`, `GET /me/invitations`, `POST /me/invitations/{id}/accept`;
  аккаунт создаётся в Keycloak, письмо с настройкой пароля и OTP; нельзя выдать права, которых нет у себя.
- CLI `tenants create` создаёт владельцу аккаунт в Keycloak и шлёт письмо.
- docker-compose: Mailpit, `KC_HOSTNAME` для единого issuer, переменные для API/BFF.
- ADR 0005.

Фактические проверки:
- `dotnet build` — без ошибок и предупреждений.
- `dotnet test` — 62 из 62: unit 16, architecture 6, integration 40 (SQL Server и Keycloak 26.4 в Testcontainers).
  Новое: 7 тестов приглашений; 3 end-to-end теста с настоящим Keycloak — вход паролем и OTP через BFF, вызов API
  через прокси, отказ без CSRF и с чужим Origin, logout; API отклоняет токен без подписи и с чужим audience;
  Keycloak admin-клиент создаёт и находит аккаунты.
- Вручную в `docker compose`: вход owner.kentron с настройкой OTP → `/bff/user` 200 → `/api/v1/me/tenants`
  через BFF 200; приглашение ассистента → аккаунт создан, письмо «Update Your Account» пришло в Mailpit.

Не сделано (по плану):
- Вход клиентов по SMS-коду — фаза 7.
- Страница входа и интерфейс — задача 1.4 (сейчас после выхода BFF ведёт на `/`, где пока ничего нет).

Риски:
- Сессии BFF в памяти: при перезапуске BFF пользователи входят заново; для нескольких экземпляров нужен общий кеш.
- Шаблоны писем Keycloak пока стандартные (англ.); армянские тексты — вместе с интерфейсом.

## 1.2 Tenancy и данные (15.12.2026)

Сделано:
- Domain: `Tenant`, `User` (глобальный, связь с IdP по issuer+sub), `TenantMembership`, `Role`, `RolePermission`,
  `MembershipRole` (таблица UserRoles), каталог `Permissions` (раздел 06 без Inventory.*), шаблоны ролей
  `RoleTemplates` (владелец, администратор, врач, ассистент, регистратор, бухгалтер).
- Platform: `AuditLogEntry` (append-only, без значений полей), `OutboxMessage`, `IdempotencyRecord` (уникален в клинике).
- EF Core 10 + SQL Server: `AppDbContext`, миграция `InitialTenancy`, global query filters для всех `ITenantOwned`,
  защита при сохранении, автоматический аудит, составные FK `(TenantId, Id)`, RowVersion.
- `TenantContext`, `TenantAccessService`, `TenantProvisioningService` (клиника + роли + владелец + outbox-событие).
- API: JWT Bearer (настройка Keycloak — в 1.3), `/api/v1/me/tenants`, `/api/v1/tenants/{id}`, `/members`, `/roles`,
  `/audit-log`; чужая клиника = 404, нет права = 403; Problem Details для ошибок.
- CLI в бинарнике API: `migrate`, `tenants create`, `seed-dev` (две вымышленные клиники).
- ADR 0004 «Изоляция клиник».

Фактические проверки:
- `dotnet build` — без ошибок и предупреждений.
- `dotnet test` — 50 из 50: unit 14, architecture 6, integration 30 (SQL Server 2022 в Testcontainers).
  Изоляция проверена на двух клиниках: API (404 на все маршруты чужой клиники, 401/403, отключённое членство,
  врач в двух клиниках), данные (фильтры для каждой таблицы, без контекста — пусто, запрет записи в чужую клинику,
  FK в базе отвергает роль чужой клиники, аудит только на добавление), миграции совпадают с моделью.
- `docker compose up`: API применил миграцию, `/health/ready` 200; `seed-dev` создал две клиники, в AuditLogs 24 записи.

Не сделано в этой задаче (по плану):
- Вход через Keycloak, BFF, приглашения, MFA — задача 1.3. Пока API принимает JWT, но клиентов в realm нет,
  поэтому вручную вызвать API можно только из тестов.
- Обработка Outbox (Worker) и middleware Idempotency-Key — фаза 3; таблицы уже есть.

Риски:
- Хранить ли данные вне Армении — ждёт юриста (ADR 0003).

## 1.1 Документы и каркас (15.12.2026)

Сделано:
- ТЗ v2.0 перенесено в `docs/spec/` — 33 файла по разделам, у затронутых разделов пометка об изменениях v2.1;
  документ v2.1 целиком — `docs/spec/v2.1-changes.md`. Текст извлечён из PDF автоматически: схемы и таблицы
  сохранены как текстовые блоки, при сомнении сверяйтесь с PDF.
- Backend solution `backend/DentClinicHub.sln` (.NET 10): Api, Application, Domain, Infrastructure, Contracts,
  SharedKernel, Bff; Central Package Management, warnings as errors.
- API: Serilog, Problem Details, OpenAPI (Development), `/health/live`, `/health/ready` (SQL Server), `/api/v1/info`.
- BFF: каркас с health checks (OIDC/cookie/CSRF — задача 1.3).
- Тесты: UnitTests (TenantId), ArchitectureTests (6 правил зависимостей слоёв), IntegrationTests (health API и BFF,
  в том числе с настоящим SQL Server через Testcontainers).
- `docker-compose.yml`: SQL Server 2022, Keycloak 26.4 (realm `dentclinichub` импортируется при старте), API, BFF.
- CI: `.github/workflows/ci.yml` — restore, build, test; сборка Docker-образов API и BFF; проверка compose.
- CLAUDE.md, AGENTS.md, ROADMAP.md, README.md, ADR 0001–0003.

Фактические проверки:
- `dotnet build -c Release` — без ошибок и предупреждений.
- `dotnet test` — 15 из 15 зелёные (Testcontainers SQL Server 2022).
- `docker compose up`: SQL Server и Keycloak healthy; API `/health/live` 200, `/health/ready` 200,
  `/api/v1/info` 200; BFF `/health/ready` 200; Keycloak отдаёт OIDC discovery realm `dentclinichub`.
  Образы API/BFF в среде разработки агента собраны из `dotnet publish` на хосте, потому что прокси этой среды
  не пропускает NuGet изнутри `docker build`. Сборка по `infrastructure/docker/backend.Dockerfile` проверяется в CI.

Решения:
- CI на GitHub Actions вместо Azure DevOps — ADR 0002.
- `/health/ready` пока проверяет сервер SQL (база `master`): база приложения появится с миграциями в 1.2,
  тогда проверка расширяется.
- Worker не создан: по v2.1 он нужен с фазы 3.

Риски и открытые вопросы:
- Регион хостинга — ADR 0003 в статусе «предложено», ждёт юриста.
- Keycloak 26.4 закреплён по тегу minor-версии; обновлять осознанно.

## Как продолжить

«Изучи PROGRESS.md, ROADMAP.md и разделы docs/spec/ 21, 25, 27, 28. Выполни задачу 2.6 «Первая настройка и приёмка фазы».
Запусти проверки, обнови документацию и остановись.»
