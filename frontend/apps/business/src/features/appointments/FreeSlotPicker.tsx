import { DateTime } from "luxon";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  type FreeSlot,
  type FreeSlotQuery,
  useFreeSlots,
} from "../../api/appointments";
import { useCurrentTenant } from "../../app/tenantContext";
import { SecondaryButton } from "../../components/Form";

/** What the form needs from a picked slot: the clinic date and time, the doctor and the chair. */
export interface PickedSlot {
  date: string;
  time: string;
  doctorId: string;
  chairId: string;
}

/**
 * "Nearest free time" (task 3.7): asks the server for free starts with the form's services, length and (optionally)
 * doctor, and fills the form with the one the user picks. The booking engine still checks it on booking.
 */
export function FreeSlotPicker({
  query,
  zone,
  onPick,
}: {
  query: FreeSlotQuery;
  zone: string;
  onPick: (slot: PickedSlot) => void;
}) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const [requested, setRequested] = useState(false);
  const [anyDoctor, setAnyDoctor] = useState(true);
  const ready =
    query.serviceIds.length > 0 || query.durationMinutes !== undefined;
  const slots = useFreeSlots(
    tenant.id,
    { ...query, doctorId: anyDoctor ? undefined : query.doctorId },
    requested && ready,
  );
  const label = (s: FreeSlot) => {
    const start = DateTime.fromISO(s.startAtUtc, { zone }).setLocale(
      i18n.language,
    );
    return `${start.toLocaleString({ weekday: "short", day: "numeric", month: "short" })} ${start.toFormat("HH:mm")} · ${s.doctorName} · ${s.chairName}`;
  };

  return (
    <div
      className="space-y-2 rounded-md bg-slate-50 p-3"
      data-testid="free-slots"
    >
      <div className="flex flex-wrap items-center gap-3">
        <SecondaryButton
          disabled={!ready}
          onClick={() =>
            requested ? void slots.refetch() : setRequested(true)
          }
        >
          {t("freeSlots.find")}
        </SecondaryButton>
        <label className="flex items-center gap-2 text-sm">
          <input
            type="checkbox"
            checked={anyDoctor}
            onChange={(e) => setAnyDoctor(e.target.checked)}
          />
          {t("freeSlots.anyDoctor")}
        </label>
        {!ready && (
          <span className="text-sm text-slate-500">
            {t("freeSlots.needService")}
          </span>
        )}
      </div>
      {requested && ready && slots.isFetching && (
        <p className="text-sm text-slate-500">{t("common.loading")}</p>
      )}
      {requested && ready && slots.isError && (
        <p className="text-sm text-red-700">{t("common.error")}</p>
      )}
      {requested && ready && slots.data && (
        <ul className="flex flex-wrap gap-2" aria-label={t("freeSlots.list")}>
          {slots.data.slots.length === 0 && (
            <li className="text-sm text-slate-500">{t("freeSlots.none")}</li>
          )}
          {slots.data.slots.map((s) => (
            <li key={`${s.startAtUtc}-${s.doctorId}`}>
              <button
                type="button"
                className="rounded-md bg-white px-3 py-1.5 text-sm ring-1 ring-teal-600 hover:bg-teal-50"
                onClick={() => {
                  const start = DateTime.fromISO(s.startAtUtc, { zone });
                  onPick({
                    date: start.toISODate() ?? "",
                    time: start.toFormat("HH:mm"),
                    doctorId: s.doctorId,
                    chairId: s.chairId,
                  });
                }}
              >
                {label(s)}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
