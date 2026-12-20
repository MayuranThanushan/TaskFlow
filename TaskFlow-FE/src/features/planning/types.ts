import type { components } from '../../api/generated'
type S = components['schemas']
export type ProjectPlan = S['ProjectPlanDto']
export type TaskPlan = S['TaskPlanDto']
export type TaskPlanSummary = S['TaskPlanSummaryDto']
export type Label = S['TaskLabelDto']
export type Milestone = S['MilestoneDto']
export type LinkedTask = S['LinkedTaskDto']
export type Recurrence = S['RecurrenceDto']
export type ProjectCalendar = S['ProjectCalendarDto']
export const labelColors = ['slate', 'blue', 'violet', 'green', 'amber', 'red', 'teal', 'pink'] as const
/** A calendar date has no time or zone, so format it as written. */
export function calendarDate(value: string) { const [year, month, day] = value.split('-').map(Number); return new Date(year, month - 1, day).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' }) }
