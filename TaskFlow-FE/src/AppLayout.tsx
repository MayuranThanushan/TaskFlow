import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, NavLink, Outlet, useLocation, useMatch } from 'react-router-dom'
import { Icon } from './components/Workspace'
import { useAuth } from './features/auth/auth-context'
import { ShellSlotsContext } from './features/companies/shell-slots'
import { setTheme, useTheme } from './theme'
import type { Theme } from './theme'

const titles: Record<string, string> = { '/work': 'My work', '/login': 'Sign in', '/register': 'Create account', '/dashboard': 'Overview', '/activity': 'Activity center', '/profile': 'Profile', '/account-security': 'Account security', '/account-security/mfa': 'Authenticator', '/invitations/accept': 'Invitation', '/invitations': 'Invitations', '/forgot-password': 'Password recovery', '/request-verification': 'Email verification', '/verify-email': 'Verify email', '/reset-password': 'Reset password', '/projects': 'Projects', '/projects/new': 'Create project', '/': 'A clearer way to work', '/companies': 'Companies', '/team': 'Team & access', '/audit': 'Company audit', '/policy': 'Policy & capacity', '/notifications': 'Inbox', '/plan': 'Plan & data', '/developer': 'API & webhooks' }
const projectTitles: Record<string, string> = { '/activity': 'Project activity', '/tasks': 'Tasks', '/tasks/new': 'Create task', '/board': 'Board', '/calendar': 'Calendar', '/planning': 'Labels & milestones', '/edit': 'Edit project', '/invitations': 'Project invitations', '': 'Project' }
function pageTitle(path: string) {
  const project = path.match(/^\/projects\/[^/]+(.*)$/)
  return titles[path] ?? (project ? projectTitles[project[1]] : path.startsWith('/views/') ? 'Saved view' : /^\/tasks\/[^/]+(\/edit)?$/.test(path) ? 'Task' : undefined) ?? 'Page not found'
}

const themes: { value: Theme; label: string; icon: string }[] = [{ value: 'light', label: 'Light theme', icon: 'sun' }, { value: 'system', label: 'Match device theme', icon: 'device' }, { value: 'dark', label: 'Dark theme', icon: 'moon' }]
function ThemeSwitch() {
  const theme = useTheme()
  return <div className="theme-switch" role="group" aria-label="Colour theme">{themes.map(option => <button key={option.value} type="button" aria-pressed={theme === option.value} aria-label={option.label} title={option.label} onClick={() => setTheme(option.value)}><Icon name={option.icon} size={16} /></button>)}</div>
}

export function AppLayout({ companiesEnabled, lifecycleEnabled }: { companiesEnabled: boolean; lifecycleEnabled: boolean }) {
  const { session, signOut, refresh } = useAuth()
  const [pending, setPending] = useState(false), [error, setError] = useState('')
  const [switcher, setSwitcher] = useState<HTMLElement | null>(null), [manage, setManage] = useState<HTMLElement | null>(null), [actions, setActions] = useState<HTMLElement | null>(null), [crumb, setCrumb] = useState<HTMLElement | null>(null)
  const slots = useMemo(() => ({ switcher, manage, actions, crumb }), [switcher, manage, actions, crumb])
  const lock = useRef(false), toggle = useRef<HTMLButtonElement>(null)
  const location = useLocation()
  const [openAt, setOpenAt] = useState<string>()
  const menuOpen = openAt === location.pathname
  const company = useMatch('/companies/:workspaceId/*')?.params.workspaceId
  const base = company ? '/companies/' + company : ''
  const routePath = company ? location.pathname.slice(base.length) : location.pathname
  const title = pageTitle(routePath)
  const signedIn = session.status === 'authenticated'
  const resources = !!company || !lifecycleEnabled
  const previousPath = useRef(location.pathname)
  useEffect(() => {
    document.title = `${title} | TaskFlow`
    if (previousPath.current !== location.pathname) document.getElementById('main-content')?.focus()
    previousPath.current = location.pathname
  }, [location.pathname, title])

  const logout = async () => {
    if (lock.current) return
    lock.current = true; setPending(true); setError('')
    try { await signOut() }
    catch { setError('We could not sign you out. Please try again.') }
    finally { lock.current = false; setPending(false) }
  }
  return <ShellSlotsContext value={slots}><div className={'app-shell ' + (signedIn ? 'workspace-shell' : 'guest-shell')}>
    <a className="skip-link" href="#main-content">Skip to content</a>
    <header className={'app-header' + (menuOpen ? ' menu-open' : '')} onKeyDown={event => { if (event.key === 'Escape' && menuOpen) { setOpenAt(undefined); toggle.current?.focus() } }}>
      <div className="sidebar"><div className="brand-row"><Link className="brand" to={signedIn ? resources ? base + '/dashboard' : '/companies' : '/'}><span className="brand-mark" aria-hidden="true">T</span>TaskFlow</Link>
        {signedIn && <button ref={toggle} type="button" className="menu-toggle" aria-expanded={menuOpen} aria-controls="app-navigation" onClick={() => setOpenAt(menuOpen ? undefined : location.pathname)}><Icon name={menuOpen ? 'close' : 'menu'} />Menu</button>}</div>
      <nav id="app-navigation" aria-label="Main navigation">
        {signedIn ? <>
          <div className="nav-slot" ref={setSwitcher} />
          <div className="nav-group">
            {companiesEnabled && !company && <NavLink to="/companies"><Icon name="switch" />Companies</NavLink>}
            {resources && <>
              <NavLink to={base + '/dashboard'}><Icon name="overview" />Overview</NavLink>
              {company && <NavLink to={base + '/work'}><Icon name="tasks" />My work</NavLink>}
              <NavLink to={base + '/projects'} className={({ isActive }) => isActive || routePath.startsWith('/tasks/') ? 'active' : ''}><Icon name="projects" />Projects</NavLink>
              <NavLink to={base + '/activity'}><Icon name="activity" />Activity</NavLink>
            </>}
          </div>
          <div className="nav-slot" ref={setManage} />
          <div className="nav-footer">
            <NavLink className="nav-account" to="/profile"><span className="user-avatar" aria-hidden="true">{session.user.displayName.slice(0, 1).toUpperCase()}</span><span><span className="nav-account-name">{session.user.displayName}</span><small>Profile and account</small></span></NavLink>
            <div className="nav-footer-row"><ThemeSwitch /><button className="button subtle small" disabled={pending} onClick={() => void logout()}>{pending ? 'Signing out...' : 'Sign out'}</button></div>
          </div>
        </> : <><ThemeSwitch />{session.status === 'anonymous' && <>
          <NavLink to="/login">Sign in</NavLink>
          <Link className="button small primary" to="/register">Create account</Link>
        </>}</>}
      </nav></div>
    </header>
    <div className="app-body">
      {signedIn && <section className="workspace-topbar" aria-label="Page tools"><p className="crumbs"><span ref={setCrumb} /><strong>{title}</strong></p><div className="topbar-actions" ref={setActions} /></section>}
      {error && signedIn && <p className="error-summary" role="alert">{error}</p>}
      {signedIn && session.message && <div className="connection-banner" role="status">{session.message}{' '}<button className="text-button" onClick={() => void refresh()}>Try again</button></div>}
      <main id="main-content" tabIndex={-1}><Outlet /></main>
      <footer className="app-footer"><span>TaskFlow</span><span>A clearer way to work.</span></footer>
    </div>
  </div></ShellSlotsContext>
}
