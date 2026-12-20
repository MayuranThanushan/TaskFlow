export const dayKey = (date: Date) => [date.getFullYear(), String(date.getMonth() + 1).padStart(2, '0'), String(date.getDate()).padStart(2, '0')].join('-')
/** "2026-12" from a link, or the current month when the value is missing or invalid. */
export function monthOf(value: string | null, now = new Date()) {
  const match = value?.match(/^(2[01]\d\d)-(0[1-9]|1[0-2])$/)
  return match ? new Date(Number(match[1]), Number(match[2]) - 1, 1) : new Date(now.getFullYear(), now.getMonth(), 1)
}
export function shiftMonth(month: Date, by: number) { return dayKey(new Date(month.getFullYear(), month.getMonth() + by, 1)).slice(0, 7) }
/** Whole Monday-first weeks covering the month. Local calendar days, so a clock change never skips or repeats one. */
export function monthWeeks(month: Date) {
  const start = new Date(month.getFullYear(), month.getMonth(), 1 - (month.getDay() + 6) % 7), weeks: Date[][] = []
  for (let offset = 0; offset < 42; offset += 7) {
    const week = Array.from({ length: 7 }, (_, day) => new Date(start.getFullYear(), start.getMonth(), start.getDate() + offset + day))
    if (offset > 0 && week[0].getMonth() !== month.getMonth()) break
    weeks.push(week)
  }
  return weeks
}
