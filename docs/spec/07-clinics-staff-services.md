# 07. Клиники, персонал и справочник услуг

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §2.1, §3.3): `Service.ClassificationCode`, `Service.HealthServiceCode`; врач в нескольких клиниках — блок ExternalBusy (`DoctorScheduleException`).

Clinic Management Сущности: Tenant, Clinic, Branch, Room, DentalChair, ClinicSettings, WorkingHours, Holiday. Реквизиты: Name, LegalName, RegistrationNumber, TaxNumber, Address, Phone, Email, Website, Logo, TimeZone, Currency, DefaultLanguage, Status. Управление филиалами, кабинетами, креслами, ресурсами, часами работы, перерывами и праздниками. Владелец управляет приглашениями и настройками публикации.

## Employee Management
Employee, Doctor, Specialization, EmployeeBranch, DoctorSchedule, DoctorScheduleException, EmployeeAbsence, EmployeeCommissionRule. Имя, контакты, фото, квалификация, сертификаты, специализация, услуги, филиалы, активность, смены, отпуска, индивидуальная длительность услуг. Комиссии и вознаграждения врачей — после базового финансового модуля.

## Service Catalog
Service, ServiceCategory, PriceList, PriceListItem, GlobalServiceCategory, GlobalService, GlobalServiceTranslation, ClinicServiceMapping, MarketplaceServiceOffering. Категории: консультации, диагностика, терапия, эндодонтия, хирургия, имплантация, ортодонтия, ортопедия, детская стоматология, гигиена и эстетика.

- Локальная услуга содержит название, описание, категорию, цену, валюту, длительность, активность; прайсы могут различаться по филиалам. Счета сохраняют исторические snapshots цен и названий.
- Глобальный каталог сопоставляет эквивалентные услуги разных клиник; не считать разные процедуры одинаковыми лишь по названию. Управление справочником и модерация сопоставлений — в Admin.
- Marketplace offering: PublicOfferingId, TenantId, BranchId, ClinicServiceId, GlobalServiceId, PriceType (Fixed/StartingFrom/Range/ConsultationRequired), PriceFrom/To, Currency, Duration, BookingDuration, Buffers, BookingEnabled, RequiresConsultation/Confirmation, Deposit, PublicationStatus.
- Не показывать ориентировочную цену как гарантированную. Если длительность и стоимость зависят от осмотра, предлагать консультацию или заявку.
