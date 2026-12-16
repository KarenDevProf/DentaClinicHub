import { DateTime } from "luxon";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  type SeriesResult,
  useBookingOptions,
  useCreateAppointment,
  useCreateSeries,
} from "../../api/appointments";
import type { Branch } from "../../api/clinic";
import { usePatientActions, usePatientSearch } from "../../api/patients";
import { zonedTimeToUtc } from "../../app/format";
import { useCurrentTenant } from "../../app/tenantContext";
import {
  FormError,
  PrimaryButton,
  SecondaryButton,
  SelectField,
  TextField,
} from "../../components/Form";
import { useFieldError } from "../../components/fieldError";
import { BookingError } from "../appointments/AppointmentActions";
import { FreeSlotPicker } from "../appointments/FreeSlotPicker";

const newKey = () => crypto.randomUUID();
const intervals = [1, 2, 3, 4, 6, 8, 12, 26];

/** Finds a patient by name, phone or card number, or creates a short card (name and phone) without leaving the calendar. */
function PatientPicker({
  value,
  onChange,
}: {
  value: { id: string; name: string } | null;
  onChange: (p: { id: string; name: string } | null) => void;
}) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const canCreate = (tenant.myPermissions ?? []).includes("Patients.Create");
  const [search, setSearch] = useState("");
  const [creating, setCreating] = useState(false);
  const [card, setCard] = useState({ firstName: "", lastName: "", phone: "" });
  const found = usePatientSearch(tenant.id, search.trim(), false, 1);
  const { save } = usePatientActions(tenant.id, undefined);
  const fieldError = useFieldError(save.error);

  if (value) {
    return (
      <div className="flex items-center gap-3 text-sm">
        <span>
          {t("calendar.patient")}:{" "}
          <span className="font-medium" data-testid="picked-patient">
            {value.name}
          </span>
        </span>
        <SecondaryButton onClick={() => onChange(null)}>
          {t("calendar.changePatient")}
        </SecondaryButton>
      </div>
    );
  }

  if (creating) {
    return (
      <fieldset className="space-y-2">
        <legend className="text-sm font-medium text-slate-700">
          {t("calendar.quickPatient")}
        </legend>
        <div className="grid gap-3 sm:grid-cols-3">
          <TextField
            label={t("patient.lastName")}
            name="quickLastName"
            value={card.lastName}
            onChange={(v) => setCard({ ...card, lastName: v })}
            error={fieldError("lastName")}
            required
          />
          <TextField
            label={t("patient.firstName")}
            name="quickFirstName"
            value={card.firstName}
            onChange={(v) => setCard({ ...card, firstName: v })}
            error={fieldError("firstName")}
            required
          />
          <TextField
            label={t("patient.phone")}
            name="quickPhone"
            type="tel"
            value={card.phone}
            onChange={(v) => setCard({ ...card, phone: v })}
            error={fieldError("phone")}
          />
        </div>
        <FormError
          error={save.error}
          fields={["lastName", "firstName", "phone"]}
        />
        <div className="flex gap-2">
          <PrimaryButton
            type="button"
            disabled={
              save.isPending || !card.firstName.trim() || !card.lastName.trim()
            }
            onClick={() =>
              save.mutate(
                {
                  firstName: card.firstName.trim(),
                  lastName: card.lastName.trim(),
                  middleName: null,
                  dateOfBirth: null,
                  gender: null,
                  phone: card.phone.trim() || null,
                  email: null,
                  address: null,
                  preferredLanguage: null,
                  emergencyContact: null,
                  source: null,
                },
                {
                  onSuccess: (p) =>
                    onChange({
                      id: p.id,
                      name: `${p.lastName} ${p.firstName}`,
                    }),
                },
              )
            }
          >
            {t("calendar.createPatient")}
          </PrimaryButton>
          <SecondaryButton onClick={() => setCreating(false)}>
            {t("common.cancel")}
          </SecondaryButton>
        </div>
      </fieldset>
    );
  }

  return (
    <div className="space-y-2">
      <TextField
        label={t("calendar.findPatient")}
        name="calendarPatientSearch"
        value={search}
        onChange={setSearch}
        hint={t("calendar.findPatientHint")}
      />
      {search.trim().length >= 2 && (
        <ul
          className="divide-y divide-slate-100 rounded-md ring-1 ring-slate-200"
          aria-label={t("calendar.foundPatients")}
        >
          {(found.data?.items ?? []).slice(0, 5).map((p) => (
            <li key={p.id}>
              <button
                type="button"
                className="w-full px-3 py-2 text-left text-sm hover:bg-slate-50"
                onClick={() => onChange({ id: p.id, name: p.fullName })}
              >
                <span className="font-medium">{p.fullName}</span>
                <span className="ml-2 text-slate-500">
                  №{p.patientNumber}
                  {p.phone ? ` · ${p.phone}` : ""}
                </span>
              </button>
            </li>
          ))}
          {found.data?.items.length === 0 && (
            <li className="px-3 py-2 text-sm text-slate-500">
              {t("calendar.noPatientsFound")}
            </li>
          )}
        </ul>
      )}
      {canCreate && (
        <SecondaryButton onClick={() => setCreating(true)}>
          {t("calendar.quickPatient")}
        </SecondaryButton>
      )}
    </div>
  );
}

/**
 * Booking from the calendar: the clicked slot gives the time and the doctor or chair; the server's booking engine
 * computes the length and checks the slot (a busy slot comes back as a clear 409 message).
 */
export function CalendarBooking({
  branch,
  start,
  doctorId: clickedDoctor,
  chairId: clickedChair,
  onClose,
}: {
  branch: Branch;
  start: Date;
  doctorId?: string;
  chairId?: string;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const options = useBookingOptions(tenant.id, branch.id);
  const create = useCreateAppointment(tenant.id);
  const local = DateTime.fromJSDate(start, { zone: branch.timeZoneId });
  const [form, setForm] = useState({
    date: local.toISODate() ?? "",
    time: local.toFormat("HH:mm"),
    doctorId: clickedDoctor ?? "",
    chairId: clickedChair ?? "",
    serviceIds: [] as string[],
    durationMinutes: "",
    reason: "",
  });
  const [patient, setPatient] = useState<{ id: string; name: string } | null>(
    null,
  );
  const [repeat, setRepeat] = useState({
    on: false,
    intervalWeeks: 4,
    count: 3,
  });
  const series = useCreateSeries(tenant.id);
  const [report, setReport] = useState<SeriesResult | null>(null);
  const [key, setKey] = useState(newKey);
  const fieldError = useFieldError(create.error ?? series.error);
  const change = (patch: Partial<typeof form>) => {
    setForm((f) => ({ ...f, ...patch }));
    setKey(newKey());
    create.reset();
    series.reset();
  };
  const doctorId = form.doctorId || options.data?.doctors[0]?.doctorId || "";
  const chairId = form.chairId || options.data?.chairs[0]?.chairId || "";
  // Only a list filter: the server checks that the doctor provides each service.
  const services = (options.data?.services ?? []).filter(
    (s) => s.doctorIds.length === 0 || s.doctorIds.includes(doctorId),
  );

  return (
    <form
      className="max-w-3xl space-y-3 rounded-lg bg-white p-4 ring-1 ring-slate-200"
      aria-label={t("calendar.newVisit")}
      onSubmit={(e) => {
        e.preventDefault();
        if (!patient) return;
        const body = {
          branchId: branch.id,
          patientId: patient.id,
          doctorId,
          chairId,
          startAtUtc: zonedTimeToUtc(form.date, form.time, branch.timeZoneId),
          serviceIds: form.serviceIds,
          durationMinutes: form.durationMinutes
            ? Number(form.durationMinutes)
            : null,
          source: "Reception",
          reason: form.reason || null,
          notes: null,
        };
        if (repeat.on) {
          const { startAtUtc, ...rest } = body;
          series.mutate(
            {
              body: {
                ...rest,
                firstStartAtUtc: startAtUtc,
                intervalWeeks: repeat.intervalWeeks,
                count: repeat.count,
              },
              idempotencyKey: key,
            },
            { onSuccess: setReport },
          );
        } else {
          create.mutate({ body, idempotencyKey: key }, { onSuccess: onClose });
        }
      }}
    >
      <div className="flex items-center justify-between">
        <h2 className="font-medium">{t("calendar.newVisit")}</h2>
        <SecondaryButton onClick={onClose}>
          {t("common.cancel")}
        </SecondaryButton>
      </div>
      <PatientPicker value={patient} onChange={setPatient} />
      <div className="grid gap-3 sm:grid-cols-4">
        <TextField
          label={t("booking.date")}
          name="calendarDate"
          type="date"
          value={form.date}
          onChange={(v) => change({ date: v })}
          required
        />
        <div>
          <label
            htmlFor="field-calendarTime"
            className="block text-sm font-medium text-slate-700"
          >
            {t("booking.time")}
          </label>
          <input
            id="field-calendarTime"
            type="time"
            step={300}
            required
            value={form.time}
            onChange={(e) => change({ time: e.target.value })}
            className="mt-1 block w-full rounded-md border border-slate-300 px-3 py-2 text-sm"
          />
          {fieldError("startAtUtc") && (
            <p className="mt-1 text-sm text-red-700">
              {fieldError("startAtUtc")}
            </p>
          )}
        </div>
        <SelectField
          label={t("booking.doctor")}
          name="calendarDoctor"
          value={doctorId}
          onChange={(v) => change({ doctorId: v, serviceIds: [] })}
          disabled={false}
          error={fieldError("doctorId")}
          options={(options.data?.doctors ?? []).map((d) => ({
            value: d.doctorId,
            label: d.name,
          }))}
        />
        <SelectField
          label={t("booking.chair")}
          name="calendarChair"
          value={chairId}
          onChange={(v) => change({ chairId: v })}
          disabled={false}
          error={fieldError("chairId")}
          options={(options.data?.chairs ?? []).map((c) => ({
            value: c.chairId,
            label: `${c.name} (${c.roomName})`,
          }))}
        />
      </div>
      <fieldset>
        <legend className="text-sm font-medium text-slate-700">
          {t("booking.services")}
        </legend>
        <div className="mt-1 grid gap-1 sm:grid-cols-2">
          {services.map((s) => (
            <label
              key={s.serviceId}
              className="flex items-center gap-2 text-sm"
            >
              <input
                type="checkbox"
                checked={form.serviceIds.includes(s.serviceId)}
                onChange={(e) =>
                  change({
                    serviceIds: e.target.checked
                      ? [...form.serviceIds, s.serviceId]
                      : form.serviceIds.filter((id) => id !== s.serviceId),
                  })
                }
              />
              {s.name}
            </label>
          ))}
        </div>
        {fieldError("serviceIds") && (
          <p className="mt-1 text-sm text-red-700">
            {fieldError("serviceIds")}
          </p>
        )}
      </fieldset>
      <div className="grid gap-3 sm:grid-cols-3">
        <TextField
          label={t("booking.duration")}
          name="calendarDuration"
          inputMode="numeric"
          value={form.durationMinutes}
          onChange={(v) => change({ durationMinutes: v })}
          error={fieldError("durationMinutes")}
          hint={t("booking.durationHint")}
        />
        <div className="sm:col-span-2">
          <TextField
            label={t("booking.reason")}
            name="calendarReason"
            value={form.reason}
            onChange={(v) => change({ reason: v })}
            error={fieldError("reason")}
          />
        </div>
      </div>
      <FreeSlotPicker
        zone={branch.timeZoneId}
        query={{
          branchId: branch.id,
          serviceIds: form.serviceIds,
          doctorId,
          durationMinutes: form.durationMinutes
            ? Number(form.durationMinutes)
            : undefined,
          from: form.date,
        }}
        onPick={(slot) => change(slot)}
      />
      <fieldset className="flex flex-wrap items-end gap-3">
        <legend className="sr-only">{t("series.title")}</legend>
        <label className="flex items-center gap-2 text-sm">
          <input
            type="checkbox"
            checked={repeat.on}
            onChange={(e) => setRepeat({ ...repeat, on: e.target.checked })}
          />
          {t("series.repeat")}
        </label>
        {repeat.on && (
          <>
            <div className="w-40">
              <SelectField
                label={t("series.every")}
                name="seriesInterval"
                value={String(repeat.intervalWeeks)}
                onChange={(v) =>
                  setRepeat({ ...repeat, intervalWeeks: Number(v) })
                }
                disabled={false}
                error={fieldError("intervalWeeks")}
                options={intervals.map((w) => ({
                  value: String(w),
                  label: t("series.weeks", { count: w }),
                }))}
              />
            </div>
            <div className="w-32">
              <SelectField
                label={t("series.count")}
                name="seriesCount"
                value={String(repeat.count)}
                onChange={(v) => setRepeat({ ...repeat, count: Number(v) })}
                disabled={false}
                error={fieldError("count")}
                options={Array.from({ length: 11 }, (_, i) =>
                  String(i + 2),
                ).map((v) => ({ value: v, label: v }))}
              />
            </div>
          </>
        )}
      </fieldset>
      <BookingError error={create.error ?? series.error} />
      {report ? (
        <SeriesReport
          report={report}
          zone={branch.timeZoneId}
          onClose={onClose}
        />
      ) : (
        <PrimaryButton
          disabled={
            create.isPending ||
            series.isPending ||
            !patient ||
            !doctorId ||
            !chairId
          }
        >
          {t("booking.submit")}
        </PrimaryButton>
      )}
    </form>
  );
}

/** What a series booked and which dates did not fit, with the reason in words (task 3.7). */
function SeriesReport({
  report,
  zone,
  onClose,
}: {
  report: SeriesResult;
  zone: string;
  onClose: () => void;
}) {
  const { t, i18n } = useTranslation();
  const when = (iso: string) =>
    DateTime.fromISO(iso, { zone })
      .setLocale(i18n.language)
      .toLocaleString({
        ...DateTime.DATE_MED_WITH_WEEKDAY,
        hour: "2-digit",
        minute: "2-digit",
      });
  const reason = (code: string) =>
    t(`booking.unavailable.${code}`, {
      defaultValue: t(`booking.error.${code}`, {
        defaultValue: t("common.saveFailed"),
      }),
    });
  return (
    <div
      role="status"
      className="space-y-2 rounded-md bg-teal-50 p-3 text-sm"
      data-testid="series-report"
    >
      <p className="font-medium">
        {t("series.created", { count: report.created.length })}
      </p>
      <ul className="list-disc pl-5">
        {report.created.map((a) => (
          <li key={a.id}>{when(a.startAtUtc)}</li>
        ))}
      </ul>
      {report.skipped.length > 0 && (
        <>
          <p className="font-medium text-amber-900">
            {t("series.skipped", { count: report.skipped.length })}
          </p>
          <ul
            className="list-disc pl-5 text-amber-900"
            data-testid="series-skipped"
          >
            {report.skipped.map((s) => (
              <li key={s.startAtUtc}>
                {when(s.startAtUtc)}: {reason(s.reason)}
              </li>
            ))}
          </ul>
        </>
      )}
      <SecondaryButton onClick={onClose}>{t("calendar.close")}</SecondaryButton>
    </div>
  );
}
