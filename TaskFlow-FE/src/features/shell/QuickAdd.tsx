import { useState } from 'react'
import type { ApiClient } from '../../api/client'
import { RetryError } from '../../components/Feedback'
import { Modal } from '../../components/Modal'
import { useApiResource } from '../../hooks/use-api-resource'
import { useSave } from '../../hooks/use-save'
import { useAuth } from '../auth/auth-context'
import { Link } from '../companies/navigation'
import type { ProjectPage } from '../projects/types'
import type { TaskCreate, TaskItem } from '../tasks/types'

/** Creates a To do task with only a title required. Everything else can be added later on the task. */
export function QuickAdd({ client, projectId, onClose, onCreated }: { client: ApiClient; projectId?: string; onClose: () => void; onCreated: (task: TaskItem) => void }) {
  const { session } = useAuth()
  const projects = useApiResource<ProjectPage>(client, '/projects?pageSize=100&sortBy=updatedAtUtc&sortDirection=desc')
  const items = projects.result.status === 'ready' ? projects.result.data.items : []
  const [title, setTitle] = useState(''), [chosen, setChosen] = useState(projectId ?? ''), [priority, setPriority] = useState<TaskItem['priority']>('Medium'), [due, setDue] = useState(''), [mine, setMine] = useState(!projectId)
  const { pending, error, run } = useSave()
  const project = chosen || items[0]?.id || ''
  return <Modal labelledBy="quick-add-title" onClose={onClose} busy={pending}>
    <h2 id="quick-add-title">New task</h2>
    <form aria-busy={pending} onSubmit={event => {
      event.preventDefault()
      if (!title.trim() || !project) return
      void run(async signal => {
        // A chosen day means the end of that day for the person adding it.
        const data: TaskCreate = { title: title.trim(), description: null, priority, assigneeId: mine ? session.user?.id ?? null : null, dueDateUtc: due ? new Date(due + 'T23:59:00').toISOString() : null }
        const task = await client.request<TaskItem>({ url: '/projects/' + encodeURIComponent(project) + '/tasks', method: 'post', data, signal })
        if (!signal.aborted) onCreated(task)
      })
    }}><fieldset disabled={pending}>
      {error && <p className="error-summary" role="alert">{error}</p>}
      <div className="form-field"><label htmlFor="quick-title">What needs to be done?</label><input id="quick-title" data-autofocus required maxLength={200} value={title} autoComplete="off" onChange={event => setTitle(event.target.value)} /></div>
      {projects.result.status === 'error' ? <RetryError message="Your projects could not be loaded." retry={projects.retry} /> : <div className="form-field"><label htmlFor="quick-project">Project</label><select id="quick-project" value={project} disabled={projects.result.status !== 'ready'} onChange={event => setChosen(event.target.value)}>{projectId && !items.some(item => item.id === projectId) && <option value={projectId}>This project</option>}{items.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select>
        {projects.result.status === 'ready' && items.length === 0 && !projectId && <p className="field-hint">You need a project first. <Link to="/projects/new">Create a project</Link></p>}</div>}
      <div className="field-pair"><div className="form-field"><label htmlFor="quick-priority">Priority</label><select id="quick-priority" value={priority} onChange={event => setPriority(event.target.value as TaskItem['priority'])}>{['Low', 'Medium', 'High'].map(value => <option key={value}>{value}</option>)}</select></div>
        <div className="form-field"><label htmlFor="quick-due">Due date <span className="optional">(optional)</span></label><input id="quick-due" type="date" value={due} onChange={event => setDue(event.target.value)} /></div></div>
      <label className="check-row"><input type="checkbox" checked={mine} onChange={event => setMine(event.target.checked)} />Assign to me</label>
      <div className="form-actions modal-actions"><button type="button" className="button subtle" onClick={onClose}>Cancel</button><button className="button primary" disabled={!title.trim() || !project}>{pending ? 'Adding task...' : 'Add task'}</button></div>
    </fieldset></form>
  </Modal>
}
