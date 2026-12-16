import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import {
  type Appointment,
  type StatusChange,
  useAppointmentActions,
  useAppointmentHistory,
} from "../../api/appointments";
import { ApiError } from "../../api/client";
import { formatDateTime, zonedTimeToUtc } from "../../app/format";
import { useCurrentTenant } from "../../app/tenantContext";
import {
  PrimaryButton,
  SecondaryButton,
  TextField,
} from "../../components/Form";

/** Explains a refused booking or step: the slot reason, a validation code, or a lost connection (safe to retry). */
export function BookingError({ error }: { error: unknown }) {
  const { t } = useTranslation();
  if (!error) return null;
  let text = t("common.saveFailed");
  if (!(error instanceof ApiError)) {
    text = t("booking.error.network");
  }
  if (error instanceof ApiError && error.code === "SLOT_UNAVAILABLE") {
    text = t(`booking.unavailable.${error.reason ?? "busy"}`, {
      defaultValue: t("booking.unavailable.busy"),
    });
  } else if (error instanceof ApiError && error.code) {
    text = t(`booking.error.${error.code}`, {
      defaultValue: t(`validation.${error.code}`, {
        defaultValue: t("common.saveFailed"),
      }),
    });
  }

  return (
    <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
      {text}
    </p>
  );
}

const steps = ["confirm", "arrive", "start", "complete", "no-show"] as const;

/** Buttons come from the server's allowed actions, filtered by the user's permissions (the server checks both again). */
export function AppointmentActions({ a }: { a: Appointment }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const granted = new Set(tenant.myPermissions ?? []);
  const { step, cancel, reschedule } = useAppointmentActions(tenant.id);
  const navigate = useNavigate();
  const canOpenVisit = granted.has("MedicalRecords.Read");
  const [mode, setMode] = useState<"none" | "cancel" | "move" | "history">(
    "none",
  );
  const [reason, setReason] = useState("");
  const [date, setDate] = useState("");
  const [time, setTime] = useState("");
  const history = useAppointmentHistory(tenant.id, a.id, mode === "history");
  const can = (action: string) => {
    if (!a.allowedActions.includes(action)) return false;
    if (action === "cancel") return granted.has("Appointments.Cancel");
    if (action === "start" || action === "complete")
      return (
        granted.has("Appointments.Update") &&
        granted.has("MedicalRecords.Create")
      );
    return granted.has("Appointments.Update");
  };
  const error = step.error ?? cancel.error ?? reschedule.error;

  return (
    <div className="mt-2 space-y-2">
      <div className="flex flex-wrap gap-2">
        {steps.filter(can).map((action) => (
          <SecondaryButton
            key={action}
            disabled={step.isPending}
            onClick={() =>
              step.mutate(
                { id: a.id, action },
                {
                  // "Start visit" opens the doctor's visit screen (task 4.2).
                  onSuccess: (r) => {
                    if (action === "start" && r?.encounterId && canOpenVisit)
                      void navigate(`/t/${tenant.id}/encounters/${r.encounterId}`);
                  },
                },
              )
            }
          >
            {t(`booking.action.${action}`)}
          </SecondaryButton>
        ))}
        {can("reschedule") && (
          <SecondaryButton
            onClick={() => setMode(mode === "move" ? "none" : "move")}
          >
            {t("booking.action.reschedule")}
          </SecondaryButton>
        )}
        {can("cancel") && (
          <SecondaryButton
            onClick={() => setMode(mode === "cancel" ? "none" : "cancel")}
          >
            {t("booking.action.cancel")}
          </SecondaryButton>
        )}
        {a.encounterId && canOpenVisit && (
          <Link
            to={`/t/${tenant.id}/encounters/${a.encounterId}`}
            className="rounded-md px-3 py-2 text-sm text-teal-700 ring-1 ring-teal-700 hover:bg-teal-50"
          >
            {t("encounter.open")}
          </Link>
        )}
        <SecondaryButton
          onClick={() => setMode(mode === "history" ? "none" : "history")}
        >
          {t("booking.action.history")}
        </SecondaryButton>
      </div>
      {mode === "cancel" && (
        <form
          className="flex flex-wrap items-end gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            cancel.mutate(
              { id: a.id, reason },
              { onSuccess: () => setMode("none") },
            );
          }}
        >
          <div className="w-72">
            <TextField
              label={t("booking.cancelReason")}
              name={`cancel-${a.id}`}
              value={reason}
              onChange={setReason}
              required
            />
          </div>
          <PrimaryButton disabled={cancel.isPending}>
            {t("booking.action.cancelConfirm")}
          </PrimaryButton>
        </form>
      )}
      {mode === "move" && (
        <form
          className="flex flex-wrap items-end gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            reschedule.mutate(
              {
                id: a.id,
                startAtUtc: zonedTimeToUtc(date, time, tenant.timeZoneId),
              },
              { onSuccess: () => setMode("none") },
            );
          }}
        >
          <TextField
            label={t("booking.newDate")}
            name={`move-date-${a.id}`}
            type="date"
            value={date}
            onChange={setDate}
            required
          />
          <div>
            <label
              htmlFor={`field-move-time-${a.id}`}
              className="block text-sm font-medium text-slate-700"
            >
              {t("booking.newTime")}
            </label>
            <input
              id={`field-move-time-${a.id}`}
              type="time"
              step={300}
              required
              value={time}
              onChange={(e) => setTime(e.target.value)}
              className="mt-1 block rounded-md border border-slate-300 px-3 py-2 text-sm"
            />
          </div>
          <PrimaryButton disabled={reschedule.isPending}>
            {t("booking.action.move")}
          </PrimaryButton>
        </form>
      )}
      {mode === "history" && history.data && (
        <ol
          className="space-y-1 text-xs text-slate-600"
          data-testid="appointment-history"
        >
          {history.data.map((h, i) => (
            <li key={i}>
              <HistoryLine h={h} />
            </li>
          ))}
        </ol>
      )}
      <BookingError error={error} />
    </div>
  );
}

function HistoryLine({ h }: { h: StatusChange }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  return (
    <>
      {formatDateTime(h.changedAtUtc, i18n.language, tenant.timeZoneId)} ·{" "}
      {t(`booking.status.${h.toStatus}`, { defaultValue: h.toStatus })}
      {h.changedBy && ` · ${h.changedBy}`}
      {h.reason && ` · ${h.reason}`}
    </>
  );
}
