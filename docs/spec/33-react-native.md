# 33. React Native, качество и команды разработки

> Без изменений в v2.1.

Мобильная архитектура — после Web MVP React Native + Expo, TypeScript, Expo Router или React Navigation (выбрать один), TanStack Query; отдельный native UI и shared API types/validation/localization. Использовать Expo development builds при нужных native modules. SecureStore/OS Keychain/Keystore для токенов, PKCE с системным браузером, проверенные app/universal links. Отдельные OIDC clients iOS/Android, без client secret. Без persisted PHI/offline medical cache по умолчанию; при logout очищать данные. Разрешения location/camera/notifications запрашивать по назначению, возможность ручного выбора города.

## Push, release и мобильные проверки
Expo Notifications или APNs/FCM за provider abstraction; device token ownership, rotation, unregister; push без диагнозов, с безопасной навигацией после auth. Проверить native maps, permissions, background/foreground, offline и network errors, deep links, token refresh, 409 slot conflict, safe area, accessibility. Native signing, EAS Build или локальная сборка, CI secret storage, App Store/Google Play privacy review; не публиковать без разрешения. Тесты: Jest/React Native Testing Library или согласованный эквивалент, Maestro/Detox для E2E на устройствах.

## Команды проверки — создать scripts в package.json

## dotnet restore backend/DentaClinicHub.sln
dotnet build backend/DentaClinicHub.sln dotnet test backend/DentaClinicHub.sln cd frontend pnpm install --frozen-lockfile pnpm run generate:api pnpm run lint pnpm run typecheck pnpm run test pnpm run build pnpm run test:e2e

Команды — требования к будущему репозиторию, не выполненные проверки. При первичной инициализации создать lockfile обычным pnpm install; затем CI использует frozen lockfile. Скрипты корня workspace оркестрировать Turborepo, OpenAPI генерировать из проверенной схемы API. E2E запускать после старта тестовых сервисов и seed.

## Definition of Done для frontend
Реальные API интеграции, loading/empty/error states, server validation, responsive и accessibility, права и tenant switch, безопасная сессия, проверка TS типов, lint, unit и E2E, production build и обновление документации. Отдельно фиксировать непроверенные возможности и ограничения.
