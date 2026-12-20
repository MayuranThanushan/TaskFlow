import { NavLink, useParams } from 'react-router-dom'
import type { ApiClient } from '../../api/client'
import { Icon } from '../../components/Workspace'
import { Link } from '../companies/navigation'
import { planningEnabled } from '../flags'

/** One place to switch between views of the same project. */
export function ProjectNav({ client, projectId }: { client: ApiClient; projectId: string }) {
  const { workspaceId } = useParams()
  if (!client.resourceKey.startsWith('workspace:') || !workspaceId) return <Link className="text-link" to={'/projects/' + encodeURIComponent(projectId)}>Back to project</Link>
  const base = '/companies/' + workspaceId + '/projects/' + encodeURIComponent(projectId)
  const views = [{ to: '', label: 'Summary', icon: 'overview' }, { to: '/board', label: 'Board', icon: 'board' }, { to: '/tasks', label: 'List', icon: 'list' }, ...(planningEnabled() ? [{ to: '/calendar', label: 'Calendar', icon: 'calendar' }, { to: '/planning', label: 'Labels & milestones', icon: 'flag' }] : []), { to: '/activity', label: 'History', icon: 'activity' }]
  return <nav className="project-nav" aria-label="Project views">{views.map(view => <NavLink key={view.to} to={base + view.to} end={view.to === '' || view.to === '/tasks'}><Icon name={view.icon} size={17} />{view.label}</NavLink>)}</nav>
}
