import { DateTime } from 'luxon';
import { useTranslation } from 'react-i18next';
import type { Appointment } from '../../api/appointments';

/**
 * The day's schedule as a plain table for paper (v2.1 §4: works when the internet drops later in the day). Hidden on
 * screen; the print stylesheet shows only this block.
 */
export function PrintDay({ branchName, day, zone, visits }: { branchName: string; day: DateTime; zone: string; visits: Appointment[] }) {
  const { t, i18n } = useTranslation();
  const date = day.toISODate();
  const local = (iso: string) => DateTime.fromISO(iso, { zone });
  const rows = visits
    .filter((a) => local(a.startAtUtc).toISODate() === date)
    .sort((x, y) => x.doctorName.localeCompare(y.doctorName) || x.startAtUtc.localeCompare(y.startAtUtc));
  const time = (iso: string) => local(iso).toFormat('HH:mm');

  return (
    <section className="dch-print hidden print:block" data-testid="print-day">
      <h2 className="text-lg font-semibold">
        {branchName} · {new Intl.DateTimeFormat(i18n.language, { dateStyle: 'full', timeZone: zone }).format(day.toJSDate())}
      </h2>
      {rows.length === 0 ? (
        <p>{t('booking.empty')}</p>
      ) : (
        <table className="mt-2 w-full border-collapse text-sm">
          <thead>
            <tr className="text-left">
              <th className="border-b py-1">{t('booking.time')}</th>
              <th className="border-b py-1">{t('booking.doctor')}</th>
              <th className="border-b py-1">{t('booking.chair')}</th>
              <th className="border-b py-1">{t('calendar.patient')}</th>
              <th className="border-b py-1">{t('booking.services')}</th>
              <th className="border-b py-1">{t('calendar.status')}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((a) => (
              <tr key={a.id} data-testid="print-row">
                <td className="border-b py-1">
                  {time(a.startAtUtc)}–{time(a.endAtUtc)}
                </td>
                <td className="border-b py-1">{a.doctorName}</td>
                <td className="border-b py-1">{a.chairName}</td>
                <td className="border-b py-1">{a.patientNumber ? `№${a.patientNumber} ${a.patientName ?? ''}` : (a.patientName ?? '')}</td>
                <td className="border-b py-1">{[...a.services.map((s) => s.name), a.reason].filter(Boolean).join(', ')}</td>
                <td className="border-b py-1">{t(`booking.status.${a.status}`, { defaultValue: a.status })}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
