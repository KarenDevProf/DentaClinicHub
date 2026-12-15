/** Dates come from the API in UTC; they are shown in the clinic's time zone and the UI language. */
export function formatDateTime(isoUtc: string, language: string, timeZone?: string): string {
  return new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short', ...(timeZone ? { timeZone } : {}) }).format(new Date(isoUtc));
}

export function formatDate(isoUtc: string, language: string): string {
  return new Intl.DateTimeFormat(language, { dateStyle: 'medium' }).format(new Date(isoUtc));
}
