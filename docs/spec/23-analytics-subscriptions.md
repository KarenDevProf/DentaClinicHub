# 23. Аналитика, подписки и монетизация

> Без изменений в v2.1.

Clinic dashboard TodayAppointments, Completed/Cancelled/NoShow, New/ReturningPatients, Revenue, OutstandingBalance, DoctorUtilization, AverageInvoiceAmount, RevenueByDoctor/Branch/Service. Фильтры периода, врача и филиала; финансовые показатели только с permissions. Выполнять SQL aggregation, не загружать полные таблицы. Разделять начисления, полученные средства, возвраты и долг.

## Marketplace analytics
ProfileViews, SearchAppearances, BookingAttempts, ConfirmedBookings, CompletedAppointments, CancelledBookings, NewCustomersFromMarketplace, ReturningCustomers, RevenueFromMarketplace. Сохранять BookingSource: Reception, ClinicWebsite, MarketplaceWeb, PatientMobile, Phone, WalkIn, ExternalIntegration.

Platform metrics: PublishedClinics, ActiveDoctors, Registered/ActiveCustomers, Searches, SuccessfulSearchRate, BookingConversionRate, RepeatBookingRate, AverageTimeToAppointment, PopularServices/Cities, SearchWithoutResults, Revenue. Определить знаменатели, период, timezone и правила дедупликации. Например, conversion = confirmed bookings / уникальные booking attempts за согласованный период; не смешивать с conversion из поисков. Privacy-friendly events без медицинских payloads.

## SaaS Admin / revenue
Plans: Starter, Professional, Business, Enterprise. Trial, limits, Feature Flags, activation/suspension, usage, health, audit, clinic verification, review moderation, global catalog, fraud monitoring. В MVP ручное управление подписками и атрибуция записей. Не лишать клинику необходимых медицинских данных при завершении подписки без утверждённой политики доступа/экспорта.

Монетизация: подписка клиник, фиксированная плата за состоявшийся приём/нового пациента, premium profile, sponsored listings, интеграции, SMS, Enterprise/White Label. Платное продвижение маркируется; рейтинг не зависит от оплаты. Комиссии, расчёты и реклама требуют договорной проверки. Цены не утверждены; проверить гипотезы на 5–10 клиниках до масштабирования.
