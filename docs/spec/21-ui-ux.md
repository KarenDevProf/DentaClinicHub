# 21. UI/UX: Business, Marketplace и Admin

> Без изменений в v2.1.

Business: React + TypeScript + Vite Collapsible sidebar, topbar, Tenant/Clinic/Branch selector, global search, notifications, profile, breadcrumbs. Меню: Dashboard, Calendar, Patients, Doctors, Employees, Dental Chart, Treatment Plans, Services, Finance, Reports, Settings, Marketplace. Пункты по permissions; API всегда проверяет права. Patient tabs: Overview, Medical History, Dental Chart, Appointments, Treatment Plans, Documents, Invoices, Payments, Activity. Calendar day/week/month/resource, SVG odontogram; Marketplace settings: публикация, услуги, врачи, окна, режим подтверждения и отмена.

## Marketplace: Next.js
Home: hero search (город, услуга, дата), Available Today, popular services, verified dentists, featured clinics, How It Works, For Clinics. Results: filters, sort, list/map, карточки с фото, адресом, рейтингом, ценой и слотами. Страницы клиники/врача/услуги, checkout, Customer Dashboard. Mobile-first filter drawer, понятные ошибки, повторный поиск при 409. Никаких фиктивных клиник в production.

## Admin: React + Vite; общая дизайн-система
Верификация, модерация отзывов, каталог, подписки, метрики, аудит. Tailwind CSS + shadcn/ui, Lucide, TanStack Table, React Hook Form + Zod, Recharts. Primary #0D9488, brand #103D40, secondary #0F172A, background #F8FAFC, surface #FFFFFF, success #16A34A, warning #D97706, error #DC2626. Light/dark mode, keyboard accessibility, контраст, responsive layout, loading/empty/error/success, confirmation dialogs, серверная пагинация. Не использовать browser alert для обычных операций.

## SEO и локализация
Next.js SSR/SSG для /clinics/{slug}, /doctors/{slug}, /services/{slug}, /cities/{citySlug}/dentists; /search динамический. Metadata, canonical, sitemap, robots.txt, Open Graph, корректные structured data, hreflang; приватные страницы не индексируются и требуют auth. en/ru/hy-AM через i18next и resources; без hardcoded UI strings. AMD/USD/EUR без конвертации в MVP; время филиала, хранение UTC. Подробнее в разделах 31–32.
