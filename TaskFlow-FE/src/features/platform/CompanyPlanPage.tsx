import { useState } from 'react'
import type { ApiClient } from '../../api/client'
import type { components } from '../../api/generated'
import { RetryError } from '../../components/Feedback'
import { useApiResource } from '../../hooks/use-api-resource'
import type { Company } from '../companies/CompanyPages'
import { fileSize } from '../planning/file-size'
import { PasswordForm } from './PasswordForm'
import '../planning/planning.css'

type Plan = components['schemas']['CompanyPlanDto']
const day = (value: string) => new Date(value).toLocaleDateString(undefined, { day: 'numeric', month: 'long', year: 'numeric' })
export function CompanyPlanPage({ client, company }: { client: ApiClient; company: Company }) {
  const { result, retry } = useApiResource<Plan>(client, '/plan')
  return <section className="projects-page"><div className="page-heading"><div><h1>Plan &amp; data</h1><p className="muted">What {company.name} uses, how to take your data with you, and how to leave.</p></div></div>
    {result.status === 'loading' && <p role="status">Loading plan...</p>}
    {result.status === 'error' && <RetryError message={result.error.message} retry={retry} />}
    {result.status === 'ready' && <>
      {result.data.readOnly && <div className="notice notice-warn" role="status"><strong>This company is read-only.</strong> {result.data.closure ? 'A closure request is open.' : 'Its plan needs attention.'} Everyone can still read and the owner can still export.</div>}
      {!result.data.readOnly && result.data.state === 'Grace' && result.data.graceEndsAtUtc && <p className="notice notice-warn" role="status">The plan needs attention before {day(result.data.graceEndsAtUtc)}. After that, the company becomes read-only. Nothing is deleted.</p>}
      <Usage plan={result.data} />
      {result.data.isOwner && <div className="settings-grid"><Export client={client} company={company} /><Closure client={client} company={company} plan={result.data} refresh={retry} /></div>}
      <OperatorLog plan={result.data} />
    </>}
  </section>
}
function Usage({ plan: { plan, usage, limits } }: { plan: Plan }) {
  const meters = [['Active projects', usage.projects, limits.projects], ['Active tasks', usage.tasks, limits.tasks], ['Members', usage.members, limits.members], ['File storage', usage.storageBytes, limits.storageBytes], ['API keys', usage.apiKeys, limits.apiKeys], ['Webhooks', usage.webhooks, limits.webhooks]] as const
  return <section className="panel" aria-labelledby="usage-title"><div className="panel-heading"><h2 id="usage-title">{plan} plan</h2><span className="muted">Counts include private projects</span></div>
    <ul className="meter-grid">{meters.map(([label, used, limit]) => {
      const full = used >= limit, close = used >= limit * .8, show = (value: number) => label === 'File storage' ? fileSize(value) : value.toLocaleString()
      return <li key={label}><span>{label}</span><strong>{show(used)} <small>of {show(limit)}</small></strong><progress className={full ? 'is-full' : close ? 'is-close' : undefined} aria-label={label + ' used'} max={limit || 1} value={Math.min(used, limit)} />{(full || close) && <span className="meter-note">{full ? 'Limit reached' : 'Nearly full'}</span>}</li>
    })}</ul><p className="field-hint">Plans are set by the TaskFlow team. No payment details are held here.</p></section>
}
function Export({ client, company }: { client: ApiClient; company: Company }) {
  const [done, setDone] = useState(false)
  return <section className="panel" aria-labelledby="export-title"><h2 id="export-title">Export your data</h2><p className="muted">Download one JSON file with members, projects, tasks, comments and planning data. Files are listed with their checksums. Private projects you cannot open are counted, not included.</p>
    {done && <p className="notice" role="status">Your export was downloaded.</p>}
    <PasswordForm id="export" button="Download export" pendingLabel="Preparing export..." onSubmit={async (password, signal) => {
      setDone(false)
      const data = await client.request<Blob>({ url: '/export', method: 'post', data: { password }, responseType: 'blob', timeout: 120_000, signal })
      if (signal.aborted) return
      const url = URL.createObjectURL(data), link = document.createElement('a')
      link.href = url; link.download = 'taskflow-company-' + company.id + '.json'; link.click()
      window.setTimeout(() => URL.revokeObjectURL(url), 1000); setDone(true)
    }} /></section>
}
function Closure({ client, company, plan, refresh }: { client: ApiClient; company: Company; plan: Plan; refresh: () => void }) {
  const [typed, setTyped] = useState('')
  if (plan.closure) return <section className="panel panel-danger" aria-labelledby="closure-title"><h2 id="closure-title">Closure requested</h2><p>Requested on {day(plan.closure.requestedAtUtc)}. The company stays readable, and can be permanently erased from {day(plan.closure.purgeAfterUtc)}.</p>
    <PasswordForm id="keep" button="Keep this company" pendingLabel="Cancelling closure..." onSubmit={async (password, signal) => { await client.request({ url: '/closure', method: 'delete', data: { password }, signal }); if (!signal.aborted) refresh() }} /></section>
  return <section className="panel panel-danger" aria-labelledby="closure-title"><h2 id="closure-title">Close this company</h2><p className="muted">The company becomes read-only at once. You have 30 days to change your mind before it can be permanently erased. Export your data first.</p>
    <PasswordForm id="close" danger button="Request closure" pendingLabel="Requesting closure..." ready={typed.trim() === company.name} onSubmit={async (password, signal) => { await client.request({ url: '/closure', method: 'post', data: { companyName: typed.trim(), password }, signal }); if (!signal.aborted) refresh() }}>
      <div className="form-field"><label htmlFor="close-name">Type <strong>{company.name}</strong> to confirm</label><input id="close-name" required maxLength={150} autoComplete="off" value={typed} onChange={event => setTyped(event.target.value)} /></div></PasswordForm></section>
}
function OperatorLog({ plan }: { plan: Plan }) {
  return <section className="panel" aria-labelledby="operator-title"><h2 id="operator-title">Actions by the TaskFlow team</h2>{plan.operatorActions.length === 0 ? <p className="muted">Nobody from the TaskFlow team has acted on this company. If they ever do, it is listed here with a reason.</p> : <ul className="settings-list">{plan.operatorActions.map(action => <li key={action.createdAtUtc + action.action}><div className="settings-row"><div><strong>{action.action}</strong><span className="muted">{action.reason}</span></div><span className="muted">{action.operator}, <time dateTime={action.createdAtUtc}>{new Date(action.createdAtUtc).toLocaleString()}</time></span></div></li>)}</ul>}</section>
}
