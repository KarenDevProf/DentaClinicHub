import { DateTime } from 'luxon';
import { useEffect, useMemo, useState } from 'react';
import { Calendar, type SlotInfo, type View } from 'react-big-calendar';
import dragAndDrop, { type EventInteractionArgs } from 'react-big-calendar/lib/addons/dragAndDrop';
import 'react-big-calendar/lib/addons/dragAndDrop/styles.css';
import 'react-big-calendar/lib/css/react-big-calendar.css';
import { useTranslation } from 'react-i18next';
import { Link, useSearchParams } from 'react-router';
import { type Appointment, useAppointmentActions } from '../../api/appointments';
import { useBranchAppointments, useCalendarGrid, type CalendarGrid } from '../../api/calendar';
import { useBranches } from '../../api/clinic';
import { useCurrentTenant } from '../../app/tenantContext';
import { SecondaryButton, SelectField } from '../../components/Form';
import { ErrorState, Loading, Notice } from '../../components/States';
import { Section } from '../../pages/Section';
import { AppointmentActions, BookingError } from '../appointments/AppointmentActions';
import { MedicalAlerts } from '../clinical/MedicalAlerts';
import { CalendarBooking } from './CalendarBooking';
import { PrintDay } from './PrintDay';
import { clinicLocalizer, resetClinicClock } from './clinicClock';

type By = 'chairs' | 'doctors';
type CalendarView = 'day' | 'week' | 'month';

interface CalendarEvent {
  id: string;
  title: string;
  start: Date;
  end: Date;
  resourceId?: string;
  /** Empty for a doctor's absence (a background block). */
  appointment?: Appointment;
}

interface CalendarResource {
  id: string;
  title: string;
}

/** Drag and drop moves a visit through the same reschedule API as the form (task 3.6). */
// The addon ships only as CommonJS: the production bundle hands over the module object, the dev server its default.
const withDragAndDrop = (dragAndDrop as unknown as { default?: typeof dragAndDrop }).default ?? dragAndDrop;
const DnDCalendar = withDragAndDrop<CalendarEvent, CalendarResource>(Calendar);

const statuses = ['Scheduled', 'Confirmed', 'Arrived', 'InProgress', 'Completed', 'Cancelled', 'NoShow'] as const;
const inactive = new Set(['Cancelled', 'NoShow']);

/** Intervals from the API as numbers, to test a grid slot quickly. */
type Span = { start: number; end: number };
const span = (i: { startAtUtc: string; endAtUtc: string }): Span => ({ start: Date.parse(i.startAtUtc), end: Date.parse(i.endAtUtc) });
const covers = (spans: readonly Span[], t: number) => spans.some((s) => s.start <= t && t < s.end);

/**
 * Where a visit may start on the grid: inside the branch's opening hours, and for a doctor column inside the doctor's
 * shift and outside an absence. Only for shading and for offering the booking form; the booking engine decides.
 */
function gridRules(grid: CalendarGrid | undefined) {
  const open = (grid?.openHours ?? []).map(span);
  const shifts = new Map<string, Span[]>();
  for (const h of grid?.doctorHours ?? []) shifts.set(h.doctorId, [...(shifts.get(h.doctorId) ?? []), span(h)]);
  const absences = new Map<string, Span[]>();
  for (const a of grid?.absences ?? []) absences.set(a.doctorId, [...(absences.get(a.doctorId) ?? []), span(a)]);
  return {
    isOpen: (t: number) => covers(open, t),
    doctorWorks: (doctorId: string, t: number) => covers(shifts.get(doctorId) ?? [], t) && !covers(absences.get(doctorId) ?? [], t),
    doctorAbsent: (doctorId: string, t: number) => covers(absences.get(doctorId) ?? [], t),
  };
}

function CalendarScreen() {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const branches = useBranches(tenant.id);
  const [params, setParams] = useSearchParams();
  const active = (branches.data ?? []).filter((b) => !b.isArchived);
  const branch = active.find((b) => b.id === params.get('branch')) ?? active[0];
  const zone = branch?.timeZoneId ?? tenant.timeZoneId;
  const viewParam = params.get('view');
  const view: CalendarView = viewParam === 'week' || viewParam === 'month' ? viewParam : 'day';
  const by: By = params.get('by') === 'doctors' ? 'doctors' : 'chairs';
  const status = params.get('status') ?? 'active';
  const today = DateTime.now().setZone(zone).toISODate() ?? '';
  const day = DateTime.fromISO(params.get('date') ?? today, { zone }).startOf('day');
  // The month view loads the visits of the month itself (the API reads at most 31 days); no grid shading there.
  const first = view === 'week' ? day.startOf('week') : view === 'month' ? day.startOf('month') : day;
  const last = view === 'week' ? first.plus({ days: 6 }) : view === 'month' ? day.endOf('month').startOf('day') : first;
  const set = (patch: Record<string, string>) =>
    setParams((p) => {
      const next = new URLSearchParams(p);
      for (const [k, v] of Object.entries(patch)) next.set(k, v);
      return next;
    });

  const localizer = clinicLocalizer(zone);
  useEffect(() => resetClinicClock, []);

  const branchId = branch?.id ?? '';
  const grid = useCalendarGrid(tenant.id, branchId, first.toISODate() ?? '', last.toISODate() ?? '', view !== 'month');
  const visits = useBranchAppointments(tenant.id, branchId, first.toUTC().toISO() ?? '', last.plus({ days: 1 }).toUTC().toISO() ?? '');
  const [booking, setBooking] = useState<{ start: Date; doctorId?: string; chairId?: string } | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const setSelected = (a: Appointment | null) => setSelectedId(a?.id ?? null);
  // Always the latest copy, so the card shows the status after an action or a refresh.
  const selected = visits.data?.find((a) => a.id === selectedId) ?? null;
  const { reschedule } = useAppointmentActions(tenant.id);
  const rules = useMemo(() => gridRules(grid.data), [grid.data]);
  const granted = new Set(tenant.myPermissions ?? []);
  const canBook = granted.has('Appointments.Create');
  const canMove = (a: Appointment) => a.allowedActions.includes('reschedule') && granted.has('Appointments.Update');

  const resources: CalendarResource[] = useMemo(
    () =>
      by === 'chairs'
        ? (grid.data?.chairs ?? []).map((c) => ({ id: c.chairId, title: `${c.name} · ${c.roomName}` }))
        : (grid.data?.doctors ?? []).map((d) => ({ id: d.doctorId, title: d.name })),
    [by, grid.data],
  );
  const colors = useMemo(() => new Map((grid.data?.doctors ?? []).map((d) => [d.doctorId, d.color])), [grid.data]);
  const events: CalendarEvent[] = useMemo(
    () =>
      (visits.data ?? [])
        .filter((a) => (status === 'all' ? true : status === 'active' ? !inactive.has(a.status) : a.status === status))
        .map((a) => ({
          id: a.id,
          title: [a.patientName ?? t('calendar.noPatient'), ...a.services.map((s) => s.name)].join(' · '),
          start: new Date(a.startAtUtc),
          end: new Date(a.endAtUtc),
          resourceId: by === 'chairs' ? a.chairId : a.doctorId,
          appointment: a,
        })),
    [visits.data, status, by, t],
  );
  const absences: CalendarEvent[] = useMemo(
    () =>
      by === 'doctors'
        ? (grid.data?.absences ?? []).map((a, i) => ({
            id: `absence-${i}`,
            title: t(`calendar.absence.${a.kind}`, { defaultValue: t('calendar.absence.Other') }),
            start: new Date(a.startAtUtc),
            end: new Date(a.endAtUtc),
            resourceId: a.doctorId,
          }))
        : [],
    [by, grid.data, t],
  );

  // Show the hours the branch is open in the range (whole hours), 08:00–20:00 when it is closed all the time.
  const hours = (grid.data?.openHours ?? []).flatMap((h) => [DateTime.fromISO(h.startAtUtc, { zone }), DateTime.fromISO(h.endAtUtc, { zone })]);
  const minHour = hours.length ? Math.min(...hours.map((h) => h.hour)) : 8;
  const maxHour = hours.length ? Math.min(24, Math.max(...hours.map((h) => (h.minute > 0 ? h.hour + 1 : h.hour)))) : 20;

  if (branches.isPending) return <Loading />;
  if (branches.isError) return <ErrorState onRetry={() => void branches.refetch()} />;
  if (!branch) return <Notice>{t('calendar.noBranches')}</Notice>;

  const canStartAt = (start: Date, resourceId: unknown) => {
    const at = start.getTime();
    if (!rules.isOpen(at) || at < Date.now()) return false;
    return by === 'doctors' && typeof resourceId === 'string' ? rules.doctorWorks(resourceId, at) : true;
  };
  const onSelectSlot = (slot: SlotInfo) => {
    if (!canBook || !canStartAt(slot.start, slot.resourceId)) return;
    const resourceId = typeof slot.resourceId === 'string' ? slot.resourceId : undefined;
    setSelected(null);
    setBooking({ start: slot.start, ...(by === 'chairs' ? { chairId: resourceId } : { doctorId: resourceId }) });
  };
  // Headers through Intl in the clinic's zone and the UI language (luxon's token formats fell back to English for hy).
  const fmt = (options: Intl.DateTimeFormatOptions) => (d: Date) => new Intl.DateTimeFormat(i18n.language, { ...options, timeZone: zone }).format(d);
  const formats = {
    dayHeaderFormat: fmt({ weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }),
    dayRangeHeaderFormat: ({ start, end }: { start: Date; end: Date }) => `${fmt({ day: 'numeric', month: 'long' })(start)} – ${fmt({ day: 'numeric', month: 'long', year: 'numeric' })(end)}`,
    dayFormat: fmt({ weekday: 'short', day: 'numeric' }),
    weekdayFormat: fmt({ weekday: 'short' }),
    monthHeaderFormat: fmt({ month: 'long', year: 'numeric' }),
  };
  const closed = new Map((grid.data?.closedDays ?? []).map((d) => [d.date, d.name]));

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        {active.length > 1 && (
          <div className="w-56">
            <SelectField
              label={t('booking.branch')}
              name="calendarBranch"
              value={branch.id}
              onChange={(v) => set({ branch: v })}
              disabled={false}
              error={undefined}
              options={active.map((b) => ({ value: b.id, label: b.name }))}
            />
          </div>
        )}
        <div className="w-44">
          <SelectField
            label={t('calendar.by')}
            name="calendarBy"
            value={by}
            onChange={(v) => set({ by: v })}
            disabled={false}
            error={undefined}
            options={(['chairs', 'doctors'] as const).map((v) => ({ value: v, label: t(`calendar.byOption.${v}`) }))}
          />
        </div>
        <div className="w-48">
          <SelectField
            label={t('calendar.status')}
            name="calendarStatus"
            value={status}
            onChange={(v) => set({ status: v })}
            disabled={false}
            error={undefined}
            options={[
              { value: 'active', label: t('calendar.statusActive') },
              { value: 'all', label: t('calendar.statusAll') },
              ...statuses.map((s) => ({ value: s, label: t(`booking.status.${s}`) })),
            ]}
          />
        </div>
        {canBook && (
          <SecondaryButton
            onClick={() => {
              setSelected(null);
              setBooking({ start: day.set({ hour: minHour }).toJSDate() });
            }}
          >
            {t('calendar.newVisit')}
          </SecondaryButton>
        )}
        <SecondaryButton onClick={() => window.print()}>{t('calendar.printDay')}</SecondaryButton>
        {canBook && (
          <Link to="import" className="text-sm text-teal-700 hover:underline print:hidden">
            {t('dataImport.open')}
          </Link>
        )}
        <span className="text-sm text-slate-500" data-testid="calendar-updated">
          {grid.isFetching || visits.isFetching
            ? t('calendar.refreshing')
            : visits.dataUpdatedAt > 0 && t('calendar.updatedAt', { time: DateTime.fromMillis(visits.dataUpdatedAt).setLocale(i18n.language).toLocaleString(DateTime.TIME_SIMPLE) })}
        </span>
      </div>
      {(grid.isError || visits.isError) && visits.data && (
        <p role="alert" className="rounded-md bg-amber-50 p-2 text-sm text-amber-900">
          {t('calendar.stale')}
        </p>
      )}
      <BookingError error={reschedule.error} />
      {(grid.isError || visits.isError) && !visits.data && (
        <ErrorState
          onRetry={() => {
            void grid.refetch();
            void visits.refetch();
          }}
        />
      )}
      {[...closed].map(([date, name]) => (
        <p key={date} className="rounded-md bg-amber-50 p-2 text-sm text-amber-900" data-testid="closed-day">
          {t('calendar.closedDay', { date: DateTime.fromISO(date).setLocale(i18n.language).toLocaleString(DateTime.DATE_MED), name })}
        </p>
      ))}
      {booking && (
        <CalendarBooking
          key={`${booking.start.getTime()}-${booking.doctorId ?? ''}-${booking.chairId ?? ''}`}
          branch={branch}
          start={booking.start}
          doctorId={booking.doctorId}
          chairId={booking.chairId}
          onClose={() => setBooking(null)}
        />
      )}
      {selected && <VisitDetails a={selected} zone={zone} onClose={() => setSelected(null)} />}
      <div className="h-[70vh] rounded-lg bg-white p-2 ring-1 ring-slate-200" data-testid="calendar">
        <DnDCalendar
          localizer={localizer}
          culture={i18n.language}
          formats={formats}
          date={day.toJSDate()}
          onNavigate={(d) => set({ date: DateTime.fromJSDate(d, { zone }).toISODate() ?? today })}
          view={view}
          views={['day', 'week', 'month']}
          onView={(v: View) => set({ view: v === 'week' || v === 'month' ? v : 'day' })}
          events={events}
          backgroundEvents={absences}
          resources={resources.length > 0 && view !== 'month' ? resources : undefined}
          resourceIdAccessor="id"
          resourceTitleAccessor="title"
          step={15}
          timeslots={4}
          min={day.set({ hour: minHour }).toJSDate()}
          max={maxHour >= 24 ? day.endOf('day').toJSDate() : day.set({ hour: maxHour }).toJSDate()}
          selectable={canBook}
          onSelectSlot={onSelectSlot}
          resizable={false}
          draggableAccessor={(e) => !!e.appointment && canMove(e.appointment)}
          onEventDrop={({ event, start, resourceId }: EventInteractionArgs<CalendarEvent>) => {
            const a = event.appointment;
            const at = new Date(start);
            if (!a || view === 'month' || at.getTime() < Date.now()) return;
            const resource = typeof resourceId === 'string' ? resourceId : undefined;
            const doctorId = by === 'doctors' && resource && resource !== a.doctorId ? resource : null;
            const chairId = by === 'chairs' && resource && resource !== a.chairId ? resource : null;
            if (at.getTime() === Date.parse(a.startAtUtc) && !doctorId && !chairId) return;
            reschedule.mutate({ id: a.id, startAtUtc: at.toISOString(), doctorId, chairId });
          }}
          onSelectEvent={(e) => {
            if (!e.appointment) return;
            setBooking(null);
            setSelected(e.appointment);
          }}
          slotPropGetter={(date, resourceId) => {
            const at = date.getTime();
            if (by === 'doctors' && typeof resourceId === 'string' && rules.doctorAbsent(resourceId, at)) return { className: 'dch-slot-absent' };
            const works = by === 'doctors' && typeof resourceId === 'string' ? rules.doctorWorks(resourceId, at) : rules.isOpen(at);
            return works ? {} : { className: 'dch-slot-closed' };
          }}
          eventPropGetter={(e) => {
            if (!e.appointment) return { className: 'dch-absence' };
            const color = colors.get(e.appointment.doctorId) ?? '#0F766E';
            return {
              className: inactive.has(e.appointment.status) ? 'dch-event-inactive' : '',
              style: { backgroundColor: color, borderColor: color },
            };
          }}
          messages={{
            today: t('calendar.today'),
            previous: t('calendar.previous'),
            next: t('calendar.next'),
            day: t('calendar.day'),
            week: t('calendar.week'),
            month: t('calendar.month'),
            showMore: (count: number) => t('calendar.more', { count }),
            noEventsInRange: t('booking.empty'),
          }}
        />
      </div>
      <PrintDay branchName={branch.name} day={day} zone={zone} visits={(visits.data ?? []).filter((a) => !inactive.has(a.status))} />
    </div>
  );
}

function VisitDetails({ a, zone, onClose }: { a: Appointment; zone: string; onClose: () => void }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const time = (iso: string) => DateTime.fromISO(iso, { zone }).setLocale(i18n.language).toLocaleString(DateTime.TIME_SIMPLE);
  return (
    <section className="max-w-3xl rounded-lg bg-white p-4 text-sm ring-1 ring-slate-200" aria-label={t('calendar.visit')} data-testid="visit-details">
      <div className="flex flex-wrap items-center gap-3">
        <span className="font-medium">
          {DateTime.fromISO(a.startAtUtc, { zone }).setLocale(i18n.language).toLocaleString(DateTime.DATE_MED)} {time(a.startAtUtc)}–{time(a.endAtUtc)}
        </span>
        <span className="rounded-full bg-slate-100 px-2 py-0.5 text-xs">{t(`booking.status.${a.status}`, { defaultValue: a.status })}</span>
        {a.patientId && (
          <Link className="text-teal-700 hover:underline" to={`/t/${tenant.id}/patients/${a.patientId}?tab=appointments`}>
            {a.patientName}
          </Link>
        )}
        <span>{a.doctorName}</span>
        <span className="text-slate-600">{a.chairName}</span>
        <span className="ml-auto">
          <SecondaryButton onClick={onClose}>{t('calendar.close')}</SecondaryButton>
        </span>
      </div>
      <p className="mt-1 text-slate-600">{[...a.services.map((s) => s.name), a.reason, a.cancelReason].filter(Boolean).join(' · ')}</p>
      {a.patientId && (
        <div className="mt-2">
          <MedicalAlerts patientId={a.patientId} />
        </div>
      )}
      <AppointmentActions a={a} />
    </section>
  );
}

/**
 * The clinic's day, week and month by chairs or by doctors (tasks 3.5, 3.6): booking from a click on a free slot,
 * status steps in the visit card, moving by drag and drop, printing the day.
 */
export function CalendarPage() {
  return (
    <Section section="calendar">
      <CalendarScreen />
    </Section>
  );
}
