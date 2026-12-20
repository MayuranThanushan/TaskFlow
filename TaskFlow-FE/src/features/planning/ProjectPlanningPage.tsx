import { useState } from 'react'
import type { ApiClient } from '../../api/client'
import { RetryError } from '../../components/Feedback'
import { useApiResource } from '../../hooks/use-api-resource'
import { useSave } from '../../hooks/use-save'
import { useParams } from '../companies/navigation'
import { ProjectNav } from '../projects/ProjectNav'
import { LabelChip } from './Chips'
import { calendarDate, labelColors } from './types'
import type { Label, Milestone, ProjectPlan } from './types'
import './planning.css'

type Change = (method: 'post' | 'put' | 'delete', path: string, data: unknown) => Promise<boolean>
type SectionProps = { plan: ProjectPlan; change: Change; pending: boolean }
export function ProjectPlanningPage({ client }: { client: ApiClient }) {
  const { projectId = '' } = useParams(), path = '/projects/' + encodeURIComponent(projectId)
  const { result, retry } = useApiResource<ProjectPlan>(client, path + '/planning')
  const [saved, setSaved] = useState<{ from: unknown; plan: ProjectPlan }>()
  const { pending, error, run } = useSave()
  const from = result.status === 'ready' ? result.data : undefined, plan = saved && saved.from === from ? saved.plan : from
  const change: Change = (method, url, data) => run(async signal => { const next = await client.request<ProjectPlan>({ url: path + url, method, data, signal }); if (!signal.aborted) setSaved({ from, plan: next }) })
  return <section className="projects-page"><ProjectNav client={client} projectId={projectId} />
    <div className="page-heading"><div><h1>Labels &amp; milestones</h1><p className="muted">Shared vocabulary and target dates for this project.</p></div></div>
    {result.status === 'loading' && <p role="status">Loading project planning...</p>}
    {result.status === 'error' && <RetryError message={result.error.status === 404 ? 'Planning is not available for this project, or your access changed.' : result.error.message} retry={retry} />}
    {error && <div className="error-summary" role="alert"><p>{error}</p><button type="button" className="button subtle small" onClick={retry}>Reload</button></div>}
    {plan && <div className="settings-grid" aria-busy={pending}><Milestones plan={plan} change={change} pending={pending} /><Labels plan={plan} change={change} pending={pending} /><Wip key={plan.settingsVersion} plan={plan} change={change} pending={pending} /></div>}
  </section>
}
function Milestones({ plan, change, pending }: SectionProps) {
  const [name, setName] = useState(''), [due, setDue] = useState('')
  return <section className="panel" aria-labelledby="milestones-title"><h2 id="milestones-title">Milestones</h2>
    {plan.milestones.length === 0 && <p className="muted">A milestone is a date the project works towards, such as a launch or a review.</p>}
    <ul className="settings-list">{plan.milestones.map(item => <MilestoneRow key={item.id + ':' + item.version} item={item} canWrite={plan.canWrite} change={change} pending={pending} />)}</ul>
    {plan.canWrite && <form className="inline-form" onSubmit={event => { event.preventDefault(); void change('post', '/milestones', { name: name.trim(), dueDate: due }).then(ok => { if (ok) { setName(''); setDue('') } }) }}>
      <div className="form-field"><label htmlFor="milestone-name">New milestone</label><input id="milestone-name" required maxLength={120} value={name} onChange={event => setName(event.target.value)} /></div>
      <div className="form-field"><label htmlFor="milestone-date">Date</label><input id="milestone-date" type="date" required value={due} onChange={event => setDue(event.target.value)} /></div>
      <button className="button primary" disabled={pending || !name.trim() || !due}>Add milestone</button></form>}
  </section>
}
function MilestoneRow({ item, canWrite, change, pending }: { item: Milestone; canWrite: boolean; change: Change; pending: boolean }) {
  const [editing, setEditing] = useState(false), [name, setName] = useState(item.name), [due, setDue] = useState(item.dueDate)
  const save = (completed: boolean) => void change('put', '/milestones/' + item.id, { name: name.trim(), dueDate: due, completed, expectedVersion: item.version })
  if (editing) return <li><form className="inline-form" onSubmit={event => { event.preventDefault(); save(!!item.completedAtUtc) }}>
    <div className="form-field"><label htmlFor={'milestone-' + item.id}>Name</label><input id={'milestone-' + item.id} required maxLength={120} value={name} onChange={event => setName(event.target.value)} /></div>
    <div className="form-field"><label htmlFor={'milestone-date-' + item.id}>Date</label><input id={'milestone-date-' + item.id} type="date" required value={due} onChange={event => setDue(event.target.value)} /></div>
    <button className="button primary small" disabled={pending || !name.trim() || !due}>Save</button><button type="button" className="button subtle small" onClick={() => { setEditing(false); setName(item.name); setDue(item.dueDate) }}>Cancel</button></form></li>
  return <li><div className="settings-row"><div><strong>{item.name}</strong><span className="muted">{item.completedAtUtc ? 'Completed' : 'Due ' + calendarDate(item.dueDate)}, {item.completedTasks} of {item.totalTasks} tasks done</span></div>
    {canWrite && <div className="row-buttons"><button type="button" className="button subtle small" disabled={pending} aria-label={(item.completedAtUtc ? 'Reopen ' : 'Complete ') + item.name} onClick={() => save(!item.completedAtUtc)}>{item.completedAtUtc ? 'Reopen' : 'Complete'}</button><button type="button" className="button subtle small" aria-label={'Edit ' + item.name} onClick={() => setEditing(true)}>Edit</button><RemoveButton name={item.name} pending={pending} onRemove={() => void change('delete', '/milestones/' + item.id, { expectedVersion: item.version })} /></div>}</div>
    {item.totalTasks > 0 && <progress aria-label={item.name + ' progress'} max={item.totalTasks} value={item.completedTasks} />}</li>
}
function Labels({ plan, change, pending }: SectionProps) {
  return <section className="panel" aria-labelledby="project-labels-title"><h2 id="project-labels-title">Labels</h2>
    {plan.labels.length === 0 && <p className="muted">Labels group tasks by theme, such as Design, Research or Bug.</p>}
    <ul className="settings-list">{plan.labels.map(label => <LabelRow key={label.id + ':' + label.version} label={label} canWrite={plan.canWrite} change={change} pending={pending} />)}</ul>
    {plan.canWrite && <LabelForm key={plan.labels.length} id="new" button="Add label" title="New label" pending={pending} onSave={(name, color) => void change('post', '/labels', { name, color })} />}
  </section>
}
function LabelRow({ label, canWrite, change, pending }: { label: Label; canWrite: boolean; change: Change; pending: boolean }) {
  const [editing, setEditing] = useState(false)
  if (editing) return <li><LabelForm id={label.id} initial={label} button="Save" title="Name" pending={pending} onSave={(name, color) => void change('put', '/labels/' + label.id, { name, color, expectedVersion: label.version })} onCancel={() => setEditing(false)} /></li>
  return <li><div className="settings-row"><LabelChip label={label} />{canWrite && <div className="row-buttons"><button type="button" className="button subtle small" aria-label={'Edit ' + label.name} onClick={() => setEditing(true)}>Edit</button><RemoveButton name={label.name} pending={pending} onRemove={() => void change('delete', '/labels/' + label.id, { expectedVersion: label.version })} /></div>}</div></li>
}
function LabelForm({ id, initial, button, title, pending, onSave, onCancel }: { id: string; initial?: Label; button: string; title: string; pending: boolean; onSave: (name: string, color: string) => void; onCancel?: () => void }) {
  const [name, setName] = useState(initial?.name ?? ''), [color, setColor] = useState(initial?.color ?? 'blue')
  return <form className="label-form" onSubmit={event => { event.preventDefault(); if (name.trim()) onSave(name.trim(), color) }}>
    <div className="inline-form"><div className="form-field"><label htmlFor={'label-name-' + id}>{title}</label><input id={'label-name-' + id} required maxLength={40} value={name} onChange={event => setName(event.target.value)} /></div><button className="button primary" disabled={pending || !name.trim()}>{button}</button>{onCancel && <button type="button" className="button subtle" onClick={onCancel}>Cancel</button>}</div>
    <fieldset className="color-choices"><legend>Colour</legend>{labelColors.map(value => <label key={value}><input type="radio" name={'label-color-' + id} value={value} checked={color === value} onChange={() => setColor(value)} /><span className={'label-chip label-' + value}>{value}</span></label>)}</fieldset></form>
}
function Wip({ plan, change, pending }: SectionProps) {
  const current = plan.wipLimit == null ? '' : String(plan.wipLimit), [limit, setLimit] = useState(current)
  return <section className="panel" aria-labelledby="wip-title"><h2 id="wip-title">Work in progress hint</h2><p className="muted">Finishing a few things at a time usually beats starting many. The board points out when In progress goes over this number. It never blocks a move.</p>
    {plan.canWrite ? <form className="inline-form" onSubmit={event => { event.preventDefault(); void change('put', '/planning/wip', { wipLimit: limit ? Number(limit) : null, expectedVersion: plan.settingsVersion }) }}><div className="form-field"><label htmlFor="wip-limit">Suggested maximum</label><input id="wip-limit" type="number" min={1} max={100} value={limit} placeholder="No hint" onChange={event => setLimit(event.target.value)} /></div><button className="button primary" disabled={pending || limit === current}>Save hint</button></form> : <p>{current ? 'Suggested maximum: ' + current : 'No hint is set.'}</p>}
  </section>
}
function RemoveButton({ name, pending, onRemove }: { name: string; pending: boolean; onRemove: () => void }) {
  const [sure, setSure] = useState(false)
  if (!sure) return <button type="button" className="button subtle small" disabled={pending} aria-label={'Delete ' + name} onClick={() => setSure(true)}>Delete</button>
  return <><button type="button" className="button subtle small" autoFocus onClick={() => setSure(false)}>Keep</button><button type="button" className="button danger small" disabled={pending} aria-label={'Confirm: delete ' + name} onClick={onRemove}>Confirm: delete</button></>
}
