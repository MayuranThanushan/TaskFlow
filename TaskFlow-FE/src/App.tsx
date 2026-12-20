import { MfaPage } from './features/auth/MfaPage'
import { InvitationProvider } from './features/invitations/InvitationProvider'
import { InvitationAcceptPage } from './features/invitations/InvitationAcceptPage'
import { Link, Route, Routes, Navigate } from 'react-router-dom'
import { api } from './api/client'
import type { ApiClient } from './api/client'
import { ProjectsPage, NewProjectPage, ProjectDetailPage, EditProjectPage } from './features/projects/ProjectPages'
import { AuthProvider } from './features/auth/AuthProvider'
import { useAuth } from './features/auth/auth-context'
import { GuestRoute, ProtectedRoute } from './features/auth/RouteGates'
import { AccountActionPage, AccountSecurityPage } from './features/auth/AccountSecurityPages'
import { AuthPage } from './features/auth/AuthPage'
import { TasksPage, NewTaskPage, TaskDetailPage, EditTaskPage } from './features/tasks/TaskPages'
import { DashboardPage } from './features/dashboard/DashboardPage'
import { ActivityPage } from './features/activity/ActivityPage'
import { ProfilePage } from './features/profile/ProfilePage'
import { AppLayout } from './AppLayout'
import { ActivityHub } from './features/activity/ActivityHub'
import { CompanyDirectory, CompanyArea } from './features/companies/CompanyPages'
import './App.css'
import './workspace.css'
import './design.css'

function HomePage() {
  const { session } = useAuth()
  return <section className="welcome">
    <p className="eyebrow">Your work. A little more organized.</p>
    <h1>Keep your<br />work moving.</h1>
    <p className="intro">Make space for what matters. Bring your projects, tasks, and team into one place.</p>
    <div className="home-actions"><Link className="button primary" to={session.status === 'authenticated' ? '/dashboard' : '/register'}>{session.status === 'authenticated' ? 'Open your workspace' : 'Create your account'}</Link>
      {session.status !== 'authenticated' && <Link className="text-link" to="/login">Already here? Sign in <span aria-hidden="true">&rarr;</span></Link>}</div>
    <div className="home-note"><span className="note-dot" />A fresh start for your next idea.</div>
  </section>
}

function NotFoundPage() {
  return <section className="session-panel"><p className="eyebrow">404</p><h1>That page is not here.</h1>
    <p>The link may have changed. Let us get you back on track.</p><Link className="button primary" to="/">Back to TaskFlow</Link></section>
}

export default function App({ client = api, companiesEnabled = import.meta.env.VITE_WORKSPACES_ENABLED === 'true' || (import.meta.env.VITE_WORKSPACES_ENABLED === undefined && import.meta.env.MODE === 'development'), lifecycleEnabled = companiesEnabled && (import.meta.env.VITE_WORKSPACE_LIFECYCLE_ENABLED === 'true' || (import.meta.env.VITE_WORKSPACE_LIFECYCLE_ENABLED === undefined && import.meta.env.MODE === 'development')), invitationsEnabled = lifecycleEnabled && import.meta.env.VITE_INVITATIONS_ENABLED === 'true', notificationsEnabled = lifecycleEnabled && import.meta.env.VITE_NOTIFICATIONS_ENABLED === 'true' }: { client?: ApiClient; companiesEnabled?: boolean; lifecycleEnabled?: boolean; invitationsEnabled?: boolean; notificationsEnabled?: boolean }) {
  return <AuthProvider client={client}><InvitationProvider><Routes><Route element={<AppLayout companiesEnabled={companiesEnabled} lifecycleEnabled={lifecycleEnabled} />}>
    <Route index element={<HomePage />} />
    <Route path="invitations/accept" element={<InvitationAcceptPage client={client} enabled={invitationsEnabled} />} />
    <Route path="forgot-password" element={<AccountActionPage key="forgot" client={client} mode="forgot" />} />
    <Route path="request-verification" element={<AccountActionPage key="resend" client={client} mode="resend" />} />
    <Route path="verify-email" element={<AccountActionPage key="confirm" client={client} mode="confirm" />} />
    <Route path="reset-password" element={<AccountActionPage key="reset" client={client} mode="reset" />} />
    <Route element={<GuestRoute />}>
      <Route path="login" element={<AuthPage key="login" mode="login" />} />
      <Route path="register" element={<AuthPage key="register" mode="register" />} />
    </Route>
    <Route element={<ProtectedRoute />}>
      {companiesEnabled && <><Route path="companies" element={<CompanyDirectory client={client} />} /><Route path="companies/:workspaceId/*" element={<CompanyArea client={client} lifecycleEnabled={lifecycleEnabled} invitationsEnabled={invitationsEnabled} notificationsEnabled={notificationsEnabled} />} /></>}
      <Route path="account-security/mfa" element={<MfaPage client={client} />} />
      <Route path="account-security" element={<AccountSecurityPage client={client} />} />
      <Route path="profile" element={<ProfilePage />} />
      <Route path="activity" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <ActivityHub client={client} />} />
      <Route path="dashboard" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <DashboardPage client={client} />} />
      <Route path="projects" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <ProjectsPage client={client} />} />
      <Route path="projects/new" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <NewProjectPage client={client} />} />
      <Route path="projects/:projectId/activity" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <ActivityPage client={client} />} />
      <Route path="projects/:projectId/tasks" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <TasksPage client={client} />} />
      <Route path="projects/:projectId/tasks/new" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <NewTaskPage client={client} />} />
      <Route path="tasks/:taskId/edit" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <EditTaskPage client={client} />} />
      <Route path="tasks/:taskId" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <TaskDetailPage client={client} />} />
      <Route path="projects/:projectId/edit" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <EditProjectPage client={client} />} />
      <Route path="projects/:projectId" element={lifecycleEnabled ? <Navigate to="/companies" replace /> : <ProjectDetailPage client={client} />} />
    </Route>
    <Route path="*" element={<NotFoundPage />} />
  </Route></Routes></InvitationProvider></AuthProvider>
}
