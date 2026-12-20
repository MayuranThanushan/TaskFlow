/** Local date and time without seconds: precise enough to act on, short enough to scan. */
export function shortDateTime(value: string) { return new Date(value).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' }) }
export function shortDate(value: string) { return new Date(value).toLocaleDateString(undefined, { dateStyle: 'medium' }) }
