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
