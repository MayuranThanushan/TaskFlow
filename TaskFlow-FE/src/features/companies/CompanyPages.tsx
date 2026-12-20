import { SavedViewPage } from '../views/SavedViews'
import { WorkEntry } from '../work/WorkEntry'
import { BoardEntry } from '../board/BoardEntry'
import { InvitationManagerPage } from '../invitations/InvitationManager'
import { NotificationInboxPage } from '../notifications/NotificationInboxPage'
import { CompanyShell } from '../shell/CompanyShell'
import { ProjectCalendarPage, ProjectPlanningPage, CompanyPlanPage, DeveloperPage } from '../lazy-pages'
import { integrationsEnabled, planningEnabled, platformEnabled } from '../flags'
import { CompanyPolicyPage } from './CompanyPolicyPage'
import { useEffect, useMemo, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, Route, Routes, useNavigate, useParams } from 'react-router-dom'
import { asApiError } from '../../api/client'
import type { components } from '../../api/generated'
import type { ApiClient } from '../../api/client'
import { useAuth } from '../auth/auth-context'
import { ProjectsPage, NewProjectPage, ProjectDetailPage, EditProjectPage } from '../projects/ProjectPages'
import { TasksPage, NewTaskPage, TaskDetailPage, EditTaskPage } from '../tasks/TaskPages'
import { DashboardPage } from '../dashboard/DashboardPage'
import { ActivityPage } from '../activity/ActivityPage'
import { ActivityHub } from '../activity/ActivityHub'
import { CompanyContext } from './company-context'
import { CompanyTeamPage, CompanyAuditPage } from './LifecyclePages'
import { Badge, Icon } from '../../components/Workspace'
import { Pagination, RetryError } from '../../components/Feedback'

export type Company = components['schemas']['WorkspaceDto']
type CompanyPage = components['schemas']['WorkspacePage']

export function CompanyDirectory({ client }: { client: ApiClient }) {
  const { session } = useAuth()
  return <CompaniesPage key={session.user?.id} client={client} />
}

export function CompaniesPage({ client }: { client: ApiClient }) {
  const [page, setPage] = useState(1)
  const [attempt, setAttempt] = useState(0)
  const [result, setResult] = useState<CompanyPage>()
  const [error, setError] = useState('')
  const [name, setName] = useState('')
  const [pending, setPending] = useState(false)
  const [saveError, setSaveError] = useState('')
  const lock = useRef(false)
  const alive = useRef(false)
  const navigate = useNavigate()
  useEffect(() => { alive.current = true; return () => { alive.current = false } }, [])
  useEffect(() => {
    const controller = new AbortController()
    let active = true
    void client.directory<CompanyPage>({ url: '/workspaces?page=' + page + '&pageSize=20', signal: controller.signal }).then(data => {
      if (active) setResult(data)
    }).catch(failure => { if (active) setError(asApiError(failure).status === 404 ? 'Company preview is not enabled on this server.' : asApiError(failure).message) })
    return () => { active = false; controller.abort() }
  }, [client, page, attempt])
  const create = async (event: FormEvent) => {
    event.preventDefault()
    if (lock.current) return
    lock.current = true; setPending(true); setSaveError('')
    try {
      const company = await client.directory<Company>({ url: '/workspaces', method: 'post', data: { name: name.trim() } })
      if (alive.current) void navigate('/companies/' + company.id + '/dashboard')
    } catch (failure) { if (alive.current) setSaveError(asApiError(failure).message) }
    finally { lock.current = false; if (alive.current) setPending(false) }
  }
  return <section className="projects-page company-directory"><div className="page-heading"><div><h1>Companies</h1><p className="muted">Choose where you want to work. Each company keeps its own projects, people and filters.</p></div></div>
    {error ? <RetryError message={error} retry={() => { setError(''); setResult(undefined); setAttempt(a => a + 1) }} /> : !result ? <p role="status">Loading companies...</p> : <>
      {result.totalCount === 0 ? <p className="notice">You do not belong to a company yet. Create one below to get started.</p> : <ul className="company-list">{result.items.map(company => <li key={company.id}><Link className="company-row" to={'/companies/' + company.id + '/dashboard'}><span className="sr-only">Open </span><span className="company-mark" aria-hidden="true">{company.name.slice(0, 1).toUpperCase()}</span><span className="company-row-name">{company.name}</span><Badge value={company.role.toLowerCase()}>{company.role}</Badge><Icon name="arrow" size={18} /></Link></li>)}</ul>}
      <Pagination label="Company pages" page={result.page} totalPages={result.totalPages} onPage={p => { setResult(undefined); setPage(p) }} />
    </>}
    <form className="panel company-create" aria-label="Create company" onSubmit={event => void create(event)}><h2>Create a company</h2><p className="muted">You will be its owner. Other companies and their projects stay separate.</p>
      <div className="inline-form"><div className="form-field"><label htmlFor="company-name">Company name</label><input id="company-name" required maxLength={150} value={name} onChange={event => setName(event.target.value)} disabled={pending} /></div>
      <button className="button primary" disabled={pending || !name.trim()}>{pending ? 'Creating company...' : 'Create company'}</button></div>{saveError && <p className="field-error" role="alert">{saveError}</p>}
    </form>
  </section>
}

export function CompanyArea({ client, lifecycleEnabled = false, invitationsEnabled = false, notificationsEnabled = false }: { client: ApiClient; lifecycleEnabled?: boolean; invitationsEnabled?: boolean; notificationsEnabled?: boolean }) {
  const { workspaceId = '' } = useParams()
  const { session } = useAuth()
  if (!/^[1-9][0-9]*$/.test(workspaceId) || BigInt(workspaceId) > 9223372036854775807n) return <section><h1>Company not available.</h1><Link to="/companies">Choose a company</Link></section>
  return <CompanyContent key={session.user?.id + ':' + workspaceId} client={client} workspaceId={workspaceId} lifecycleEnabled={lifecycleEnabled} invitationsEnabled={invitationsEnabled} notificationsEnabled={notificationsEnabled && lifecycleEnabled} />
}

function CompanyContent({ client, workspaceId, lifecycleEnabled, invitationsEnabled, notificationsEnabled }: { client: ApiClient; workspaceId: string; lifecycleEnabled: boolean; invitationsEnabled: boolean; notificationsEnabled: boolean }) {
  const [notificationRevision, setNotificationRevision] = useState(0)
  const [company, setCompany] = useState<Company>()
  const [error, setError] = useState('')
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    let active = true
    void client.directory<Company>({ url: '/workspaces/' + workspaceId, signal: controller.signal }).then(data => { if (active) setCompany(data) })
      .catch(failure => { if (active) setError(asApiError(failure).status === 404 ? 'This company is unavailable or your access has changed.' : asApiError(failure).message) })
    return () => { active = false; controller.abort() }
  }, [client, workspaceId, attempt])
  const scoped = useMemo(() => client.forWorkspace(workspaceId), [client, workspaceId])
  useEffect(() => () => scoped.cancelRequests(), [scoped])
  if (error) return <section><h1>Company not available.</h1><RetryError message={error} retry={() => { setError(''); setAttempt(a => a + 1) }} /><Link to="/companies">Choose a company</Link></section>
  if (!company) return <p role="status">Opening company...</p>
  return <CompanyContext value={{ lifecycleEnabled, invitationsEnabled, role: company.role }}><CompanyShell client={scoped} company={company} lifecycleEnabled={lifecycleEnabled} invitationsEnabled={invitationsEnabled} notificationsEnabled={notificationsEnabled} notificationRevision={notificationRevision} />
  <Routes>
    {notificationsEnabled && <Route path="notifications" element={<NotificationInboxPage client={scoped} onChanged={() => setNotificationRevision(value => value + 1)} />} />}
    {lifecycleEnabled && <><Route path="team" element={<CompanyTeamPage client={scoped} company={company} refreshCompany={() => setAttempt(a => a + 1)} />} /><Route path="audit" element={<CompanyAuditPage client={scoped} />} /><Route path="policy" element={<CompanyPolicyPage client={scoped} owner={company.role === "Owner"} />} /></>}
    <Route path="invitations" element={<InvitationManagerPage client={scoped} />} />
    <Route path="projects/:projectId/invitations" element={<InvitationManagerPage client={scoped} />} />
    <Route path="views/:viewId" element={<SavedViewPage client={scoped} />} />
      <Route path="work" element={<WorkEntry client={scoped} />} />
    <Route path="dashboard" element={<DashboardPage client={scoped} />} />
    <Route path="projects" element={<ProjectsPage client={scoped} />} />
    <Route path="projects/new" element={company.role === "Guest" ? <section><h1>Guests cannot create projects.</h1><Link to={"/companies/" + workspaceId + "/projects"}>Back to projects</Link></section> : <NewProjectPage client={scoped} />} />
    <Route path="projects/:projectId" element={<ProjectDetailPage client={scoped} />} />
    <Route path="projects/:projectId/edit" element={<EditProjectPage client={scoped} />} />
    <Route path="projects/:projectId/board" element={<BoardEntry client={scoped} />} />
    {planningEnabled() && <><Route path="projects/:projectId/calendar" element={<ProjectCalendarPage client={scoped} />} /><Route path="projects/:projectId/planning" element={<ProjectPlanningPage client={scoped} />} /></>}
    {lifecycleEnabled && platformEnabled() && <Route path="plan" element={<CompanyPlanPage client={scoped} company={company} />} />}
    {lifecycleEnabled && integrationsEnabled() && <Route path="developer" element={<DeveloperPage client={scoped} company={company} />} />}
    <Route path="projects/:projectId/tasks" element={<TasksPage client={scoped} />} />
    <Route path="projects/:projectId/tasks/new" element={<NewTaskPage client={scoped} />} />
    <Route path="projects/:projectId/activity" element={<ActivityPage client={scoped} />} />
    <Route path="tasks/:taskId" element={<TaskDetailPage client={scoped} />} />
    <Route path="tasks/:taskId/edit" element={<EditTaskPage client={scoped} />} />
    <Route path="activity" element={<ActivityHub client={scoped} />} />
    <Route path="*" element={<section><h1>That company page is not here.</h1><Link to={'/companies/' + workspaceId + '/dashboard'}>Company overview</Link></section>} />
  </Routes></CompanyContext>
}
