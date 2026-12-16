# 24. Расширения и мобильные приложения

> Без изменений в v2.1.

```text
  Модуль post-MVP                     Функциональность

  Inventory                           Product, Category, Supplier, Warehouse, StockBatch, StockMovement,
                                      PurchaseOrder, ProcedureMaterial; поступления, списания, партии, сроки,
                                      остатки, инвентаризация.

  Dental Lab                          Заказы коронок/протезов, статусы, сроки, стоимость, документы.

  Insurance                           Страховые провайдеры, покрытия, заявки и возмещения после проверки
                                      требований.

  Sterilization / Equipment           Циклы стерилизации, партии инструментов, обслуживание
                                      оборудования.

  Marketing / CRM                     Лояльность, акции, сегменты, согласия, повторные визиты без раскрытия
                                      медданных.

  Digital Consent / Imaging           Электронные согласия, снимки/DICOM, проверка клинических
                                      требований.

  AI Assistant                        Административная помощь и черновики с human review; privacy/security
                                      review, без автоматической диагностики в MVP.
```

## DentaClinicHub Patient Mobile
React Native + Expo для iOS/Android: auth, регистрация, геопоиск, список и карта, услуги, фильтры, свободные часы, hold/booking, записи, отмена/перенос, повторная запись, избранное, семья, уведомления, отзывы, разрешённые документы и оплаты. Общий API и TS client, без дублирования бизнес-логики.

## DentaClinicHub Doctor Mobile
Dashboard врача, расписание, записи сегодня, управление доступностью, статусы посещения, уведомления и разрешённые сведения пациента. Authorization Code + PKCE, OS secure storage, отзыв сессий, по умолчанию без локального хранения медданных. Expo Notifications/APNs/FCM через абстракцию, без диагнозов на lock screen. Проверить SDK, native modules, signing, store policies, лицензии. Web UI не переиспользовать как native UI; общими остаются типы, API client, validation и i18n. Подробнее в разделе 33.
