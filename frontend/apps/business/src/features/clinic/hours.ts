import type { OpeningInterval } from '../../api/clinic';

/** ISO days, Monday first, as the API sends them (1 = Monday … 7 = Sunday). */
export const isoDays = [1, 2, 3, 4, 5, 6, 7] as const;

export interface Period {
  start: string; // "HH:mm"
  end: string;
}

export type Week = Record<number, Period[]>;

const hhmm = (time: string) => time.slice(0, 5);

/** API intervals → editable week (every day present; an empty day is closed). */
export function toWeek(intervals: readonly OpeningInterval[]): Week {
  const week: Week = Object.fromEntries(isoDays.map((d) => [d, [] as Period[]]));
  for (const interval of intervals) {
    week[Number(interval.day)]?.push({ start: hhmm(interval.start), end: hhmm(interval.end) });
  }
  return week;
}

/** Editable week → API intervals. Validation (order, overlaps) is the server's job. */
export function fromWeek(week: Week): OpeningInterval[] {
  return isoDays.flatMap((day) => (week[day] ?? []).map((p) => ({ day, start: `${p.start}:00`, end: `${p.end}:00` })));
}

/** Short summary such as "Mon 09:00–13:00, 14:00–19:00" per open day. dayName gives the translated short name. */
export function summarize(intervals: readonly OpeningInterval[], dayName: (isoDay: number) => string): string[] {
  const week = toWeek(intervals);
  return isoDays
    .filter((d) => (week[d] ?? []).length > 0)
    .map((d) => `${dayName(d)} ${(week[d] ?? []).map((p) => `${p.start}–${p.end}`).join(', ')}`);
}
