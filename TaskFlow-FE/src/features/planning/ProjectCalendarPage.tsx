import type { ApiClient } from '../../api/client'
import { RetryError } from '../../components/Feedback'
import { Icon } from '../../components/Workspace'
import { useApiResource } from '../../hooks/use-api-resource'
import { useTaskCreated } from '../../hooks/use-task-created'
import { Link, useParams, useSearchParams } from '../companies/navigation'
import { ProjectNav } from '../projects/ProjectNav'
import { dayKey, monthOf, monthWeeks, shiftMonth } from './calendar'
import type { ProjectCalendar } from './types'
import './planning.css'

type Day = { tasks: ProjectCalendar['tasks']; milestones: ProjectCalendar['milestones'] }
export function ProjectCalendarPage({ client }: { client: ApiClient }) {
  const { projectId = '' } = useParams(), [params, setParams] = useSearchParams()
  const month = monthOf(params.get('month')), weeks = monthWeeks(month)
  const from = weeks[0][0], last = weeks[weeks.length - 1][6], to = new Date(last.getFullYear(), last.getMonth(), last.getDate() + 1)
  const { result, retry } = useApiResource<ProjectCalendar>(client, '/projects/' + encodeURIComponent(projectId) + '/calendar?fromUtc=' + from.toISOString() + '&toUtc=' + to.toISOString())
  useTaskCreated(retry, projectId)
  const heading = month.toLocaleDateString(undefined, { month: 'long', year: 'numeric' }), today = dayKey(new Date())
  const days = new Map<string, Day>()
  if (result.status === 'ready') {
    const at = (key: string) => { if (!days.has(key)) days.set(key, { tasks: [], milestones: [] }); return days.get(key)! }
    for (const task of result.data.tasks) at(dayKey(new Date(task.dueDateUtc))).tasks.push(task)
    for (const milestone of result.data.milestones) at(milestone.dueDate).milestones.push(milestone)
  }
  const count = result.status === 'ready' ? result.data.tasks.length + result.data.milestones.length : 0
  const cell = (day: Date) => {
    const key = dayKey(day), entry = days.get(key)
    return <td key={key} className={(day.getMonth() !== month.getMonth() ? 'is-outside ' : '') + (key === today ? 'is-today ' : '') + (entry ? 'has-items' : '')}>
      <time dateTime={key}><span className="calendar-day-name">{day.toLocaleDateString(undefined, { weekday: 'short' })} </span><span className="calendar-number">{day.getDate()}</span>{key === today && <span className="sr-only"> Today</span>}</time>
      {entry && <ul>{entry.milestones.map(item => <li key={'m' + item.id} className="calendar-milestone"><Icon name="flag" size={13} /><span>{item.name}{item.completedAtUtc ? ' (completed)' : ''}</span></li>)}
        {entry.tasks.map(item => <li key={item.id} className={'calendar-task calendar-' + item.status.toLowerCase()}><Link to={'/tasks/' + item.id}>{item.status === 'Done' && <span className="sr-only">Completed: </span>}{item.title}</Link></li>)}</ul>}</td>
  }
  return <section className="projects-page calendar-page"><ProjectNav client={client} projectId={projectId} />
    <div className="page-heading"><div><h1>Calendar</h1><p className="muted">Deadlines and milestones in your local time.</p></div>
      <div className="calendar-controls"><button type="button" className="button subtle small" aria-label="Previous month" onClick={() => setParams({ month: shiftMonth(month, -1) })}>Previous</button><h2 aria-live="polite">{heading}</h2><button type="button" className="button subtle small" aria-label="Next month" onClick={() => setParams({ month: shiftMonth(month, 1) })}>Next</button><button type="button" className="button subtle small" onClick={() => setParams({})}>Today</button></div></div>
    {result.status === 'loading' && <p role="status">Loading calendar...</p>}
    {result.status === 'error' && <RetryError message={result.error.status === 404 ? 'This calendar is not available, or your access changed.' : result.error.message} retry={retry} />}
    {result.status === 'ready' && <><p className="sr-only" role="status">{count} {count === 1 ? 'item' : 'items'} in {heading}</p>
      <table className="calendar"><caption className="sr-only">Deadlines in {heading}</caption><thead><tr>{weeks[0].map(day => <th key={day.getDay()} scope="col">{day.toLocaleDateString(undefined, { weekday: 'short' })}</th>)}</tr></thead><tbody>{weeks.map(week => <tr key={dayKey(week[0])}>{week.map(cell)}</tr>)}</tbody></table>
      {count === 0 && <div className="empty-workspace"><h2>Nothing is due this month.</h2><p>Tasks with a due date and project milestones appear here.</p></div>}</>}
  </section>
}
