import { lazy, Suspense, useCallback, useEffect, useMemo, useState } from 'react'
import { createPortal } from 'react-dom'
import { Link, NavLink, useLocation } from 'react-router-dom'
import type { ApiClient } from '../../api/client'
import { announceTaskCreated } from '../../hooks/use-task-created'
import { Icon } from '../../components/Workspace'
import { NotificationNavLink } from '../notifications/NotificationInboxPage'
import type { Company } from '../companies/CompanyPages'
import { useShellSlots } from '../companies/shell-slots'
import { integrationsEnabled, platformEnabled } from '../flags'
import { useNavigate } from '../companies/navigation'
const CommandPalette = lazy(() => import('./CommandPalette').then(module => ({ default: module.CommandPalette })))
const QuickAdd = lazy(() => import('./QuickAdd').then(module => ({ default: module.QuickAdd })))

/** Navigation, search and quick add for one open company. It only shows destinations this role can use. */
export function CompanyShell({ client, company, lifecycleEnabled, invitationsEnabled, notificationsEnabled, notificationRevision }: { client: ApiClient; company: Company; lifecycleEnabled: boolean; invitationsEnabled: boolean; notificationsEnabled: boolean; notificationRevision: number }) {
  const slots = useShellSlots(), navigate = useNavigate(), location = useLocation()
  const [panel, setPanel] = useState<'search' | 'task'>(), [created, setCreated] = useState<{ id: string; title: string }>()
  const base = '/companies/' + company.id, manager = company.role === 'Owner' || company.role === 'Admin', guest = company.role === 'Guest'
  const projectId = location.pathname.slice(base.length).match(/^\/projects\/([1-9][0-9]*)(?:\/|$)/)?.[1]
  const manage = useMemo(() => !lifecycleEnabled ? [] : [
    { to: '/team', label: 'Team & access', icon: 'team' },
    ...(manager && invitationsEnabled ? [{ to: '/invitations', label: 'Invitations', icon: 'mail' }] : []),
    ...(manager ? [{ to: '/audit', label: 'Company audit', icon: 'shield' }, { to: '/policy', label: 'Policy & capacity', icon: 'policy' }] : []),
    ...(manager && platformEnabled() ? [{ to: '/plan', label: 'Plan & data', icon: 'plan' }] : []),
    ...(manager && integrationsEnabled() ? [{ to: '/developer', label: 'API & webhooks', icon: 'code' }] : []),
  ], [lifecycleEnabled, manager, invitationsEnabled])
  const pages = useMemo(() => [{ to: '/dashboard', label: 'Overview', icon: 'overview' }, { to: '/work', label: 'My work', icon: 'tasks' }, { to: '/projects', label: 'Projects', icon: 'projects' }, ...(notificationsEnabled ? [{ to: '/notifications', label: 'Inbox', icon: 'inbox' }] : []), { to: '/activity', label: 'Activity', icon: 'activity' }, ...manage].map(page => ({ ...page, to: base + page.to })), [base, manage, notificationsEnabled])
  useEffect(() => {
    const keys = (event: KeyboardEvent) => {
      if (event.key.toLowerCase() !== 'k' || !(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey) return
      // Never cover an open dialog that may hold unsaved input.
      if (document.querySelector('dialog[open]:not(.command-palette)')) return
      event.preventDefault(); setPanel(current => current === 'search' ? undefined : 'search')
    }
    window.addEventListener('keydown', keys)
    return () => window.removeEventListener('keydown', keys)
  }, [])
  const close = useCallback(() => setPanel(undefined), [])
  const addTask = useCallback(() => setPanel('task'), [])
  return <>
    {slots.crumb && createPortal(<>{company.name} <span aria-hidden="true">/</span> </>, slots.crumb)}
    {slots.switcher && createPortal(<Link className="company-switcher" to="/companies"><span className="company-mark" aria-hidden="true">{company.name.slice(0, 1).toUpperCase()}</span><span><strong>{company.name}</strong><small>{company.role}</small></span><span className="sr-only">Switch company</span><Icon name="switch" size={16} /></Link>, slots.switcher)}
    {slots.manage && createPortal(<>
      {notificationsEnabled && <div className="nav-group"><NotificationNavLink revision={notificationRevision} client={client} workspaceId={company.id} /></div>}
      {manage.length > 0 && <div className="nav-group" role="group" aria-labelledby="nav-company"><span id="nav-company" className="nav-section">Company</span>{manage.map(page => <NavLink key={page.to} to={base + page.to}><Icon name={page.icon} />{page.label}</NavLink>)}</div>}
    </>, slots.manage)}
    {slots.actions && createPortal(<>
      <button type="button" className="search-trigger" aria-keyshortcuts="Control+K Meta+K" onClick={() => setPanel('search')}><Icon name="search" size={17} /><span>Search</span><kbd aria-hidden="true">Ctrl K</kbd></button>
      {!guest && <button type="button" className="button primary small" onClick={addTask}><Icon name="plus" size={17} />Add task</button>}
    </>, slots.actions)}
    {created && <div className="toast" role="status"><Icon name="check" size={18} /><span>Added <strong>{created.title}</strong></span><button type="button" className="text-button" onClick={() => { setCreated(undefined); void navigate('/tasks/' + created.id) }}>Open task</button><button type="button" className="icon-button" aria-label="Dismiss message" onClick={() => setCreated(undefined)}><Icon name="close" size={16} /></button></div>}
    <Suspense fallback={null}>
      {panel === 'search' && <CommandPalette client={client} pages={pages} onQuickAdd={guest ? undefined : addTask} onClose={close} />}
      {panel === 'task' && <QuickAdd client={client} projectId={projectId} onClose={close} onCreated={task => { close(); setCreated(task); announceTaskCreated(task.projectId) }} />}
    </Suspense>
  </>
}
