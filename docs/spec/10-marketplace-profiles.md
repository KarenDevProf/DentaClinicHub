# 10. Marketplace: публичные профили и публикация

> Без изменений в v2.1.

Профиль клиники ClinicPublicProfile, BranchPublicProfile, ClinicPhoto, ClinicAmenity, ClinicVerification, ClinicPublicSettings. Публичный ID, slug, display name, short/long description, logo, cover, public contacts, website, страна/город/район, адрес, координаты, часы работы, языки, страховые компании, рейтинги и число отзывов, verification status, online booking.

Публикация: Draft PendingReview Published; возможны Unpublished, Suspended, Rejected. Регистрация в CRM не публикует клинику автоматически. Клиника заполняет профиль, отправляет на проверку; Platform Admin одобряет. Скрытие Marketplace не удаляет подтверждённые записи.

## Профиль врача
DoctorPublicProfile, DoctorPublicService, DoctorEducation, DoctorCertificate, DoctorPublicLanguage, DoctorVerification. PublicId, FullName, Photo, Biography, Specializations, YearsOfExperience, Education, Certifications, Languages, Branches, AvailableServices, PriceInformation, Rating, ReviewCount, PublicationStatus, OnlineBookingEnabled. Проверка квалификации и публикации; не объединять врачей по имени автоматически.

## Настройки онлайн-записи
ClinicBookingSettings, BranchBookingSettings, DoctorBookingSettings, ServiceBookingSettings, OnlineBookingWindow, CancellationPolicy. Разрешать отдельные услуги, врачей и интервалы; остальные часы доступны только внутренней регистратуре. Настройки: Instant/Manual approval, MinimumLeadTime, BookingHorizon, SlotStep, SameDay, Cancellation/Reschedule deadlines, HoldDuration, ManualApprovalTimeout, DepositAmount, MaxActiveBookings, buffers, published windows.

Задать однозначный порядок наследования и override настроек: clinic branch doctor/service, не допуская обхода запрещающей политики. Сохранять снимок цены и правил при бронировании. Изменения профиля, услуг и расписания инвалидируют поисковую проекцию; финальная запись повторно проверяет актуальные настройки.
