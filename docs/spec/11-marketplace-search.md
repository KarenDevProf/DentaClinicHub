# 11. Marketplace: общий поиск и фильтры

> Без изменений в v2.1.

Клиент выбирает услугу, город, дату и подходящее время. Платформа возвращает все подходящие опубликованные клиники, врачей и доступные интервалы в пределах пагинации. По умолчанию сортировка по ближайшему доступному времени. Данные поиска — только публичные; не возвращать занятые записи, причины отсутствия или имена других пациентов.

```text
  Группа                              Фильтры

  География                           Country, City, District, координаты, RadiusKm, границы карты; ручной выбор
                                      района.

  Услуга / врач                       GlobalService, Clinic, Doctor, Specialization, Languages, Gender, Experience,
                                      AcceptsChildren.

  Дата и время                        DateFrom/To, TimeFrom/To, AvailableToday, HasAvailableSlots,
                                      InstantBookingOnly, срочные приёмы.

  Цена                                MinPrice, MaxPrice, Currency, PriceType; цена именно выбранной услуги.

  Качество                            MinClinicRating, MinDoctorRating, VerifiedOnly, страховка, удобства.

  Сортировка                          EarliestAvailableSlot, LowestPrice, HighestRating, NearestDistance,
                                      ReviewCount, Relevance.
```

## Search response
ClinicPublicId, ClinicName, BranchPublicId, BranchName, BranchAddress, DoctorPublicId, DoctorName, Photo, Specialization, Rating, ReviewCount, ServiceName, PriceInformation, Currency, DistanceKm, EarliestAvailableSlot, AvailableSlots, BookingMode. Нужны server-side pagination, stable sorting, поиск по имени врача/клиники/услуги, autocomplete, подсказки, альтернативные даты, корректные empty states.

## География и производительность
Countries, Cities, Districts, ClinicLocations; SQL Server geography и spatial index при необходимости. IGeocodingService, IMapProvider, IDistanceCalculator. List/Map views, nearby search, map bounds. Точную локацию использовать с разрешения; отличать расстояние по прямой от маршрута. Не сравнивать валюты без согласованной конвертации. Начать с SQL projections, а не Elasticsearch/OpenSearch. Ограничить период поиска и объём ответа, не выполнять N+1 запросов по клиникам.
