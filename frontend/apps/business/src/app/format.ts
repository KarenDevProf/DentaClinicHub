/** Dates come from the API in UTC; they are shown in the clinic's time zone and the UI language. */
export function formatDateTime(isoUtc: string, language: string, timeZone?: string): string {
  return new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short', ...(timeZone ? { timeZone } : {}) }).format(new Date(isoUtc));
}

export function formatDate(isoUtc: string, language: string): string {
  return new Intl.DateTimeFormat(language, { dateStyle: 'medium' }).format(new Date(isoUtc));
}

/** Prices are whole drams (AMD only, v2.1 §3.4). */
export function formatAmd(amount: number, language: string): string {
  return new Intl.NumberFormat(language, { style: 'currency', currency: 'AMD', maximumFractionDigits: 0 }).format(amount);
}

/** A calendar date without time ("YYYY-MM-DD", e.g. a birth date): shown as is, without time zone shifts. */
export function formatDateOnly(date: string, language: string): string {
  return new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(`${date}T00:00:00Z`));
}

/**
 * A wall-clock date and time ("YYYY-MM-DD", "HH:mm") in the given IANA zone as a UTC ISO string. The API keeps times in
 * UTC; the clinic thinks in its own clock. Two passes handle clock changes in zones that have them.
 */
export function zonedTimeToUtc(date: string, time: string, timeZone: string): string {
  const wall = Date.parse(`${date}T${time}:00Z`);
  const parts = new Intl.DateTimeFormat('en-US', {
    timeZone,
    hourCycle: 'h23',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  });
  const offset = (instant: number) => {
    const p = Object.fromEntries(parts.formatToParts(new Date(instant)).map((x) => [x.type, x.value]));
    return Date.UTC(Number(p.year), Number(p.month) - 1, Number(p.day), Number(p.hour), Number(p.minute), Number(p.second)) - instant;
  };
  const first = wall - offset(wall);
  return new Date(wall - offset(first)).toISOString();
}
