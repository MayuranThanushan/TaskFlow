import { useEffect, useState } from 'react'
import type { ApiClient } from '../../api/client'
import { RetryError } from '../../components/Feedback'
import { Badge, Icon } from '../../components/Workspace'
import { useApiResource } from '../../hooks/use-api-resource'
import { useSave } from '../../hooks/use-save'
import { Link } from '../companies/navigation'
import type { TaskItem, TaskPage } from '../tasks/types'
import { LabelChip } from './Chips'
import { calendarDate } from './types'
import type { LinkedTask, ProjectPlan, Recurrence, TaskPlan } from './types'

const statusText: Record<string, string> = { ToDo: 'To do', InProgress: 'In progress', Done: 'Completed' }
type Change = (method: 'post' | 'put' | 'delete', path: string, data: unknown) => Promise<boolean>

export function TaskPlanning({ client, task }: { client: ApiClient; task: TaskItem }) {
  const path = '/tasks/' + encodeURIComponent(task.id), project = '/projects/' + encodeURIComponent(task.projectId)
  const { result, retry } = useApiResource<TaskPlan>(client, path + '/plan')
  const options = useApiResource<ProjectPlan>(client, project + '/planning')
  const [saved, setSaved] = useState<{ from: unknown; plan: TaskPlan }>()
  const { pending, error, run } = useSave()
  if (result.status === 'loading') return <p role="status">Loading the plan for this task...</p>
  if (result.status === 'error') return result.error.status === 404 ? <p className="field-hint">Planning is not available for this task.</p> : <RetryError message={result.error.message} retry={retry} />
  const plan = saved?.from === result.data ? saved.plan : result.data, from = result.data
  const change: Change = (method, url, data) => run(async signal => { const next = await client.request<TaskPlan>({ url: path + url, method, data, signal }); if (!signal.aborted) setSaved({ from, plan: next }) })
  return <div className="task-plan" aria-busy={pending}>
    {error && <div className="error-summary" role="alert"><p>{error}</p><button type="button" className="button subtle small" onClick={retry}>Reload plan</button></div>}
    <div className="task-plan-main">
      <Checklist plan={plan} change={change} pending={pending} />
      <Links client={client} task={task} project={project} plan={plan} change={change} pending={pending} run={run} apply={next => setSaved({ from, plan: next })} />
    </div>
    <div className="task-plan-side">
      <Labels key={plan.labels.map(l => l.id).join()} plan={plan} options={options.result.status === 'ready' ? options.result.data : undefined} project={project} change={change} pending={pending} />
      <Repeat key={plan.recurrence?.version ?? '0'} task={task} value={plan.recurrence} canWrite={plan.canWrite} change={change} pending={pending} />
    </div>
  </div>
}

function Checklist({ plan, change, pending }: { plan: TaskPlan; change: Change; pending: boolean }) {
  const [text, setText] = useState('')
  const done = plan.checklist.filter(item => item.isDone).length
  if (!plan.canWrite && !plan.checklist.length) return null
  return <section className="panel" aria-labelledby="checklist-title"><div className="panel-heading"><h2 id="checklist-title">Checklist</h2>{plan.checklist.length > 0 && <span className="muted">{done} of {plan.checklist.length} done</span>}</div>
    {plan.checklist.length > 0 && <progress aria-label="Checklist progress" max={plan.checklist.length} value={done} />}
    <ul className="checklist">{plan.checklist.map(item => <li key={item.id}><label className={'check-row' + (item.isDone ? ' is-done' : '')}><input type="checkbox" checked={item.isDone} disabled={pending || !plan.canWrite} onChange={event => void change('put', '/checklist/' + item.id, { text: item.text, isDone: event.target.checked, expectedVersion: item.version })} /><span>{item.text}</span></label>{plan.canWrite && <button type="button" className="icon-button" disabled={pending} aria-label={'Remove ' + item.text} onClick={() => void change('delete', '/checklist/' + item.id, { expectedVersion: item.version })}><Icon name="close" size={16} /></button>}</li>)}</ul>
    {plan.canWrite && <form className="inline-form" onSubmit={event => { event.preventDefault(); if (text.trim()) void change('post', '/checklist', { text: text.trim() }).then(ok => { if (ok) setText('') }) }}><div className="form-field"><label htmlFor="checklist-new">Add an item</label><input id="checklist-new" value={text} maxLength={300} onChange={event => setText(event.target.value)} /></div><button className="button subtle" disabled={pending || !text.trim()}>Add</button></form>}
  </section>
}

const kinds = [{ value: 'Subtask', label: 'Subtask of this task' }, { value: 'BlockedBy', label: 'Blocks this task' }, { value: 'Related', label: 'Related to this task' }]
function Links({ client, task, project, plan, change, pending, run, apply }: { client: ApiClient; task: TaskItem; project: string; plan: TaskPlan; change: Change; pending: boolean; run: (work: (signal: AbortSignal) => Promise<void>) => Promise<boolean>; apply: (plan: TaskPlan) => void }) {
  const [adding, setAdding] = useState(false), [kind, setKind] = useState('Subtask'), [text, setText] = useState(''), [found, setFound] = useState<{ query: string; items: TaskItem[] }>()
  const query = text.trim()
  useEffect(() => {
    if (!adding) return
    const controller = new AbortController()
    const timer = window.setTimeout(() => { void client.request<TaskPage>({ url: project + '/tasks?pageSize=10&sortBy=title&sortDirection=asc' + (query ? '&search=' + encodeURIComponent(query) : ''), signal: controller.signal }).then(page => { if (!controller.signal.aborted) setFound({ query, items: page.items }) }).catch(() => { if (!controller.signal.aborted) setFound({ query, items: [] }) }) }, 180)
    return () => { window.clearTimeout(timer); controller.abort() }
  }, [adding, client, project, query])
  const groups: { title: string; items: LinkedTask[] }[] = [{ title: 'Part of', items: plan.parent ? [plan.parent] : [] }, { title: 'Subtasks', items: plan.subtasks }, { title: 'Blocked by', items: plan.blockedBy }, { title: 'Blocks', items: plan.blocks }, { title: 'Related', items: plan.related }]
  const linked = new Set([task.id, ...groups.flatMap(group => group.items.map(item => item.taskId))])
  const options = (found?.items ?? []).filter(item => !linked.has(item.id))
  const link = (id: string) => void change('post', '/links', { kind, targetTaskId: id }).then(ok => { if (ok) { setText(''); setAdding(false) } })
  const create = () => void run(async signal => {
    const created = await client.request<TaskItem>({ url: project + '/tasks', method: 'post', data: { title: query, description: null, priority: 'Medium', assigneeId: null, dueDateUtc: null }, signal })
    const next = await client.request<TaskPlan>({ url: '/tasks/' + encodeURIComponent(task.id) + '/links', method: 'post', data: { kind: 'Subtask', targetTaskId: created.id }, signal })
    if (!signal.aborted) { apply(next); setText(''); setAdding(false) }
  })
  const empty = groups.every(group => group.items.length === 0)
  if (!plan.canWrite && empty) return null
  const open = plan.blockedBy.filter(item => item.status !== 'Done').length
  return <section className="panel" aria-labelledby="links-title"><div className="panel-heading"><h2 id="links-title">Subtasks and dependencies</h2>{plan.canWrite && !adding && <button type="button" className="button subtle small" onClick={() => setAdding(true)}><Icon name="plus" size={16} />Link a task</button>}</div>
    {open > 0 && <p className="notice notice-warn"><Icon name="block" size={17} /> Waiting for {open} {open === 1 ? 'task' : 'tasks'} to finish. You can still work on this one.</p>}
    {empty && !adding && <p className="muted">Split big work into subtasks, or show what has to finish first.</p>}
    {groups.map(group => group.items.length > 0 && <div key={group.title} className="link-group"><h3>{group.title}</h3><ul>{group.items.map(item => <li key={item.linkId}><Badge value={item.status}>{statusText[item.status] ?? item.status}</Badge><Link to={'/tasks/' + item.taskId}>{item.title}</Link>{plan.canWrite && <button type="button" className="icon-button" disabled={pending} aria-label={'Unlink ' + item.title} onClick={() => void change('delete', '/links/' + item.linkId, undefined)}><Icon name="close" size={16} /></button>}</li>)}</ul></div>)}
    {adding && <div className="link-form" role="group" aria-label="Link a task"><div className="field-pair"><div className="form-field"><label htmlFor="link-kind">The other task is</label><select id="link-kind" value={kind} disabled={pending} onChange={event => setKind(event.target.value)}>{kinds.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}</select></div><div className="form-field"><label htmlFor="link-search">{kind === 'Subtask' ? 'Find or name a task' : 'Find a task in this project'}</label><input id="link-search" type="search" maxLength={200} value={text} disabled={pending} onChange={event => setText(event.target.value)} /></div></div>
      <ul className="link-results">{options.map(item => <li key={item.id}><button type="button" disabled={pending} onClick={() => link(item.id)}><Icon name="plus" size={16} /><span>{item.title}</span></button></li>)}{kind === 'Subtask' && query && <li><button type="button" disabled={pending} onClick={create}><Icon name="plus" size={16} /><span>Create a new subtask: <strong>{query}</strong></span></button></li>}</ul>
      <p className="field-hint" role="status">{!found || found.query !== query ? 'Searching...' : options.length === 0 ? 'No other matching tasks in this project.' : options.length + (options.length === 1 ? ' task' : ' tasks') + ' to choose from.'}</p>
      <button type="button" className="button subtle small" disabled={pending} onClick={() => { setAdding(false); setText('') }}>Cancel</button></div>}
  </section>
}

function Labels({ plan, options, project, change, pending }: { plan: TaskPlan; options?: ProjectPlan; project: string; change: Change; pending: boolean }) {
  const [editing, setEditing] = useState(false), [chosen, setChosen] = useState(() => plan.labels.map(label => label.id))
  return <section className="panel" aria-labelledby="labels-title"><div className="panel-heading"><h2 id="labels-title">Labels and milestone</h2>{plan.canWrite && !!options?.labels.length && !editing && <button type="button" className="button subtle small" onClick={() => setEditing(true)}>Edit labels</button>}</div>
    {!editing ? plan.labels.length ? <p className="chip-row">{plan.labels.map(label => <LabelChip key={label.id} label={label} />)}</p> : <p className="muted">No labels.</p> : <form onSubmit={event => { event.preventDefault(); void change('put', '/labels', { labelIds: chosen }).then(ok => { if (ok) setEditing(false) }) }}><fieldset disabled={pending}><legend className="sr-only">Labels for this task</legend><div className="chip-choices">{options?.labels.map(label => <label key={label.id} className="check-row"><input type="checkbox" checked={chosen.includes(label.id)} onChange={event => setChosen(now => event.target.checked ? [...now, label.id] : now.filter(id => id !== label.id))} /><LabelChip label={label} /></label>)}</div><div className="form-actions"><button className="button primary small">Save labels</button><button type="button" className="button subtle small" onClick={() => { setEditing(false); setChosen(plan.labels.map(label => label.id)) }}>Cancel</button></div></fieldset></form>}
    {plan.canWrite && !!options?.milestones.length ? <div className="form-field"><label htmlFor="task-milestone">Milestone</label><select id="task-milestone" value={plan.milestone?.id ?? ''} disabled={pending} onChange={event => void change('put', '/milestone', { milestoneId: event.target.value || null })}><option value="">No milestone</option>{options.milestones.map(item => <option key={item.id} value={item.id}>{item.name} ({calendarDate(item.dueDate)}{item.completedAtUtc ? ', completed' : ''})</option>)}</select></div>
      : plan.milestone && <p><Icon name="flag" size={16} /> {plan.milestone.name}, due {calendarDate(plan.milestone.dueDate)}</p>}
    {plan.canWrite && options && !options.labels.length && !options.milestones.length && <p className="field-hint"><Link to={project + '/planning'}>Create labels and milestones</Link> for this project to use them here.</p>}
  </section>
}

const units: Record<string, string> = { Daily: 'day', Weekly: 'week', Monthly: 'month' }
function Repeat({ task, value, canWrite, change, pending }: { task: TaskItem; value: Recurrence | null; canWrite: boolean; change: Change; pending: boolean }) {
  const [editing, setEditing] = useState(false)
  const zone = value?.timeZone ?? Intl.DateTimeFormat().resolvedOptions().timeZone
  const [first] = useState(() => { const due = new Date(task.dueDateUtc ?? Date.now()); return { date: [due.getFullYear(), String(due.getMonth() + 1).padStart(2, '0'), String(due.getDate()).padStart(2, '0')].join('-'), time: task.dueDateUtc ? String(due.getHours()).padStart(2, '0') + ':' + String(due.getMinutes()).padStart(2, '0') : '17:00' } })
  const [frequency, setFrequency] = useState(value?.frequency ?? 'Weekly'), [interval, setInterval] = useState(String(value?.interval ?? 1)), [date, setDate] = useState(value?.anchorDate ?? first.date), [time, setTime] = useState(value?.localTime ?? first.time), [ends, setEnds] = useState(value?.endsOn ?? '')
  if (!canWrite && !value) return null
  return <section className="panel" aria-labelledby="repeat-title"><div className="panel-heading"><h2 id="repeat-title">Repeat</h2>{canWrite && !editing && <button type="button" className="button subtle small" onClick={() => setEditing(true)}>{value ? 'Change' : 'Set up'}</button>}</div>
    {!editing && (value ? <><p>Every {value.interval === 1 ? units[value.frequency] : value.interval + ' ' + units[value.frequency] + 's'} at {value.localTime} ({value.timeZone}){value.endsOn ? ', until ' + calendarDate(value.endsOn) : ''}.</p>{value.pausedReason ? <p className="notice notice-warn">Paused: {value.pausedReason}</p> : value.nextDueUtc && <p className="field-hint">Next task is due <time dateTime={value.nextDueUtc}>{new Date(value.nextDueUtc).toLocaleString()}</time> and is created a day before.</p>}</> : <p className="muted">This task does not repeat.</p>)}
    {editing && <form onSubmit={event => { event.preventDefault(); void change('put', '/recurrence', { frequency, interval: Number(interval), timeZone: zone, anchorDate: date, localTime: time, endsOn: ends || null, expectedVersion: value?.version ?? '0' }).then(ok => { if (ok) setEditing(false) }) }}><fieldset disabled={pending}>
      <div className="field-pair"><div className="form-field"><label htmlFor="repeat-every">Every</label><input id="repeat-every" type="number" min={1} max={52} required value={interval} onChange={event => setInterval(event.target.value)} /></div><div className="form-field"><label htmlFor="repeat-unit">Period</label><select id="repeat-unit" value={frequency} onChange={event => setFrequency(event.target.value)}><option value="Daily">Days</option><option value="Weekly">Weeks</option><option value="Monthly">Months</option></select></div></div>
      <div className="field-pair"><div className="form-field"><label htmlFor="repeat-date">First due date</label><input id="repeat-date" type="date" required value={date} onChange={event => setDate(event.target.value)} /></div><div className="form-field"><label htmlFor="repeat-time">Time</label><input id="repeat-time" type="time" required value={time} onChange={event => setTime(event.target.value)} /></div></div>
      <div className="form-field"><label htmlFor="repeat-end">Stop after <span className="optional">(optional)</span></label><input id="repeat-end" type="date" min={date} value={ends} onChange={event => setEnds(event.target.value)} /><p className="field-hint">Times use {zone}. Changes affect future tasks only.</p></div>
      <div className="form-actions"><button className="button primary small">Save repeat</button><button type="button" className="button subtle small" onClick={() => setEditing(false)}>Cancel</button>{value && <button type="button" className="button danger small" onClick={() => void change('delete', '/recurrence', { expectedVersion: value.version })}>Stop repeating</button>}</div>
    </fieldset></form>}
  </section>
}
