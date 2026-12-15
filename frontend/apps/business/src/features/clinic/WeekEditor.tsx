import { useTranslation } from 'react-i18next';
import { isoDays, type Period, type Week } from './hours';

const defaultPeriod: Period = { start: '09:00', end: '18:00' };

/** Weekly opening hours: each day has up to four periods; a day without periods is closed; gaps are breaks. */
export function WeekEditor({ week, onChange, readOnly, error }: { week: Week; onChange: (week: Week) => void; readOnly: boolean; error?: string | undefined }) {
  const { t } = useTranslation();
  const update = (day: number, periods: Period[]) => onChange({ ...week, [day]: periods });

  return (
    <fieldset aria-describedby={error ? 'hours-error' : undefined}>
      <legend className="text-sm font-medium text-slate-700">{t('branch.hours')}</legend>
      <p className="text-xs text-slate-500">{t('branch.hoursHint')}</p>
      <div className="mt-2 divide-y divide-slate-100 rounded-lg bg-white ring-1 ring-slate-200">
        {isoDays.map((day) => {
          const periods = week[day] ?? [];
          const dayName = t(`weekday.${day}`);
          return (
            <div key={day} className="flex flex-wrap items-center gap-3 px-4 py-2" data-testid={`day-${day}`}>
              <span className="w-32 text-sm font-medium">{dayName}</span>
              {periods.length === 0 && <span className="text-sm text-slate-500">{t('branch.closed')}</span>}
              {periods.map((p, i) => (
                <span key={i} className="flex items-center gap-1">
                  <input
                    type="time"
                    aria-label={t('branch.opens', { day: dayName })}
                    value={p.start}
                    readOnly={readOnly}
                    required
                    onChange={(e) => update(day, periods.map((x, j) => (j === i ? { ...x, start: e.target.value } : x)))}
                    className="rounded border border-slate-300 px-2 py-1 text-sm"
                  />
                  –
                  <input
                    type="time"
                    aria-label={t('branch.closes', { day: dayName })}
                    value={p.end}
                    readOnly={readOnly}
                    required
                    onChange={(e) => update(day, periods.map((x, j) => (j === i ? { ...x, end: e.target.value } : x)))}
                    className="rounded border border-slate-300 px-2 py-1 text-sm"
                  />
                  {!readOnly && (
                    <button
                      type="button"
                      aria-label={t('branch.removePeriod', { day: dayName })}
                      onClick={() => update(day, periods.filter((_, j) => j !== i))}
                      className="px-1 text-slate-400 hover:text-red-700"
                    >
                      ✕
                    </button>
                  )}
                </span>
              ))}
              {!readOnly && periods.length < 4 && (
                <button
                  type="button"
                  onClick={() => update(day, [...periods, periods.length === 0 ? defaultPeriod : { start: periods[periods.length - 1]?.end ?? '14:00', end: '19:00' }])}
                  className="text-sm font-medium text-teal-700 hover:underline"
                >
                  {periods.length === 0 ? t('branch.open') : t('branch.addPeriod')}
                </button>
              )}
            </div>
          );
        })}
      </div>
      {error && (
        <p id="hours-error" className="mt-1 text-sm text-red-700">
          {error}
        </p>
      )}
    </fieldset>
  );
}
