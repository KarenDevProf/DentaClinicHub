# 09. Внутренний календарь и Appointment lifecycle

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §3.1, §3.2): Booking vs Appointment, кто блокирует слот; Arrived требует PatientId.

Appointment: Id, TenantId, BranchId, PatientId (или безопасная ссылка на заявку до идентификации), DoctorId, DentalChairId, StartAtUtc, EndAtUtc, Status, Reason, Notes, CreatedBy, CreatedAtUtc, RowVersion, BookingSource. Связи: AppointmentService, AppointmentStatusHistory, ResourceReservation, WaitingListEntry, AppointmentReminder.

```text
     Scheduled                Confirmed               Arrived               InProgress            Completed

                                 Допустимые альтернативные переходы по state machine

                                      Cancelled                        NoShow
```

## Функциональные требования
- День, неделя, месяц; группировка по врачу, филиалу, креслу; фильтры по статусу и специальности. Создание, подтверждение, перенос, отмена, регистрация прибытия, начало и завершение приёма, неявка. Drag & Drop использует тот же API переноса.
- State machine с явными разрешёнными переходами, аудитом и проверкой роли. Customer не устанавливает клинические статусы. При необходимости начало Encounter и смена Appointment status выполняются атомарно.
- Проверять рабочие часы, отпуск, перерывы, длительность услуг и доступность всех требуемых ресурсов. Перенос и отмена обновляют доступность и напоминания.

## Главный инвариант
Интервалы пересекаются, если ExistingStart < RequestedEnd AND ExistingEnd > RequestedStart. Использовать полуоткрытые интервалы [start, end). Активные Appointment и неистёкшие Holds блокируют ресурсы. Cancelled/NoShow/Expired не должны блокировать будущее время. Completed при необходимости сохраняет историческую занятость, но не создаёт ложных будущих блокировок.

Нельзя допустить пересекающиеся записи одного врача или кресла даже между разными экземплярами API. Если один врач работает в разных филиалах, ресурс врача общий в Tenant. Между независимыми Tenant использовать подтверждённую общую идентичность и согласованный ресурс; до этого конфликт между организациями не гарантируется. Учитывать время перемещения между филиалами при соответствующих настройках.
