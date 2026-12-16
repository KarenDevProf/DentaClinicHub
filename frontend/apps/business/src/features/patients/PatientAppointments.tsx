import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  type Appointment,
  useBookingOptions,
  useCreateAppointment,
  usePatientAppointments,
} from "../../api/appointments";
import { useBranches } from "../../api/clinic";
import type { Patient } from "../../api/patients";
import { formatDateTime, zonedTimeToUtc } from "../../app/format";
import { useCurrentTenant } from "../../app/tenantContext";
import { PrimaryButton, SelectField, TextField } from "../../components/Form";
import { useFieldError } from "../../components/fieldError";
import { ErrorState, Loading } from "../../components/States";
import {
  AppointmentActions,
  BookingError,
} from "../appointments/AppointmentActions";
import { FreeSlotPicker } from "../appointments/FreeSlotPicker";
import { usePatientPermissions } from "./permissions";

const sources = ["Reception", "Phone", "WalkIn"] as const;
const cardClass = "rounded-lg bg-white p-4 ring-1 ring-slate-200";
const newKey = () => crypto.randomUUID();

/** Books the patient through the server's booking engine; the server computes the length and checks the slot. */
function BookingForm({
  patient,
  branches,
}: {
  patient: Patient;
  branches: { id: string; name: string; timeZoneId: string }[];
}) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const create = useCreateAppointment(tenant.id);
  const [form, setForm] = useState({
    branchId: branches[0]?.id ?? "",
    doctorId: "",
    chairId: "",
    serviceIds: [] as string[],
    date: "",
    time: "",
    durationMinutes: "",
    source: "Reception",
    reason: "",
  });
  const [key, setKey] = useState(newKey);
  const options = useBookingOptions(tenant.id, form.branchId);
  const fieldError = useFieldError(create.error);
  const change = (patch: Partial<typeof form>) => {
    setForm((f) => ({ ...f, ...patch }));
    setKey(newKey());
    create.reset();
  };
  const doctorId = form.doctorId || options.data?.doctors[0]?.doctorId || "";
  const chairId = form.chairId || options.data?.chairs[0]?.chairId || "";
  // Only a list filter: the server checks that the doctor provides each service.
  const services = (options.data?.services ?? []).filter(
    (s) => s.doctorIds.length === 0 || s.doctorIds.includes(doctorId),
  );
  const branch = branches.find((b) => b.id === form.branchId);

  return (
    <form
      className={`${cardClass} max-w-3xl space-y-3`}
      aria-label={t("booking.title")}
      onSubmit={(e) => {
        e.preventDefault();
        if (!branch) return;
        create.mutate(
          {
            body: {
              branchId: form.branchId,
              patientId: patient.id,
              doctorId,
              chairId,
              startAtUtc: zonedTimeToUtc(
                form.date,
                form.time,
                branch.timeZoneId,
              ),
              serviceIds: form.serviceIds,
              durationMinutes: form.durationMinutes
                ? Number(form.durationMinutes)
                : null,
              source: form.source,
              reason: form.reason || null,
              notes: null,
            },
            idempotencyKey: key,
          },
          {
            onSuccess: () => {
              setForm((f) => ({
                ...f,
                serviceIds: [],
                time: "",
                durationMinutes: "",
                reason: "",
              }));
              setKey(newKey());
            },
          },
        );
      }}
    >
      <h4 className="font-medium">{t("booking.title")}</h4>
      <div className="grid gap-3 sm:grid-cols-3">
        {branches.length > 1 && (
          <SelectField
            label={t("booking.branch")}
            name="bookingBranch"
            value={form.branchId}
            onChange={(v) =>
              change({ branchId: v, doctorId: "", chairId: "", serviceIds: [] })
            }
            disabled={false}
            error={fieldError("branchId")}
            options={branches.map((b) => ({ value: b.id, label: b.name }))}
          />
        )}
        <SelectField
          label={t("booking.doctor")}
          name="bookingDoctor"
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
          name="bookingChair"
          value={chairId}
          onChange={(v) => change({ chairId: v })}
          disabled={false}
          error={fieldError("chairId")}
          options={(options.data?.chairs ?? []).map((c) => ({
            value: c.chairId,
            label: `${c.name} (${c.roomName})`,
          }))}
        />
        <TextField
          label={t("booking.date")}
          name="bookingDate"
          type="date"
          value={form.date}
          onChange={(v) => change({ date: v })}
          required
        />
        <div>
          <label
            htmlFor="field-bookingTime"
            className="block text-sm font-medium text-slate-700"
          >
            {t("booking.time")}
            <span className="text-red-600"> *</span>
          </label>
          <input
            id="field-bookingTime"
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
          label={t("booking.source")}
          name="bookingSource"
          value={form.source}
          onChange={(v) => change({ source: v })}
          disabled={false}
          error={fieldError("source")}
          options={sources.map((s) => ({
            value: s,
            label: t(`booking.sources.${s}`),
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
          name="bookingDuration"
          inputMode="numeric"
          value={form.durationMinutes}
          onChange={(v) => change({ durationMinutes: v })}
          error={fieldError("durationMinutes")}
          hint={t("booking.durationHint")}
        />
        <div className="sm:col-span-2">
          <TextField
            label={t("booking.reason")}
            name="bookingReason"
            value={form.reason}
            onChange={(v) => change({ reason: v })}
            error={fieldError("reason")}
          />
        </div>
      </div>
      {branch && (
        <FreeSlotPicker
          zone={branch.timeZoneId}
          query={{
            branchId: form.branchId,
            serviceIds: form.serviceIds,
            doctorId,
            durationMinutes: form.durationMinutes
              ? Number(form.durationMinutes)
              : undefined,
            from: form.date,
          }}
          onPick={(slot) => change(slot)}
        />
      )}
      <BookingError error={create.error} />
      <div className="flex items-center gap-3">
        <PrimaryButton disabled={create.isPending || !doctorId || !chairId}>
          {t("booking.submit")}
        </PrimaryButton>
        {create.isSuccess && (
          <span role="status" className="text-sm text-teal-700">
            {t("booking.done", {
              date: formatDateTime(
                create.data.startAtUtc,
                i18n.language,
                branch?.timeZoneId,
              ),
            })}
          </span>
        )}
      </div>
    </form>
  );
}

function AppointmentRow({ a }: { a: Appointment }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  return (
    <li className={`${cardClass} text-sm`} data-testid="appointment">
      <div className="flex flex-wrap items-center gap-3">
        <span className="font-medium">
          {formatDateTime(a.startAtUtc, i18n.language, tenant.timeZoneId)}
        </span>
        <span
          className="rounded-full bg-slate-100 px-2 py-0.5 text-xs"
          data-testid="appointment-status"
        >
          {t(`booking.status.${a.status}`, { defaultValue: a.status })}
        </span>
        <span>{a.doctorName}</span>
        <span className="text-slate-600">{a.chairName}</span>
      </div>
      <p className="mt-1 text-slate-600">
        {[
          ...a.services.map((s) => s.name),
          a.reason,
          t("booking.minutes", {
            count: Math.round(
              (Date.parse(a.endAtUtc) - Date.parse(a.startAtUtc)) / 60000,
            ),
          }),
        ]
          .filter(Boolean)
          .join(" · ")}
      </p>
      {a.cancelReason && (
        <p className="mt-1 text-slate-600">
          {t("booking.cancelledBecause", { reason: a.cancelReason })}
        </p>
      )}
      <AppointmentActions a={a} />
    </li>
  );
}

export function AppointmentsTab({ patient }: { patient: Patient }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canBook } = usePatientPermissions();
  const appointments = usePatientAppointments(tenant.id, patient.id);
  const branches = useBranches(tenant.id);
  if (appointments.isPending) return <Loading />;
  if (appointments.isError)
    return <ErrorState onRetry={() => void appointments.refetch()} />;
  const active = (branches.data ?? []).filter((b) => !b.isArchived);

  return (
    <div className="space-y-4">
      {canBook && !patient.isArchived && active.length > 0 && (
        <BookingForm patient={patient} branches={active} />
      )}
      {appointments.data.length === 0 ? (
        <p className="text-sm text-slate-500">{t("booking.empty")}</p>
      ) : (
        <ul className="max-w-3xl space-y-2">
          {appointments.data.map((a) => (
            <AppointmentRow key={a.id} a={a} />
          ))}
        </ul>
      )}
    </div>
  );
}
