import { shortDateTime } from '../../components/dates'
import { useState } from 'react'
import type { ApiClient } from '../../api/client'
import type { components } from '../../api/generated'
import { RetryError } from '../../components/Feedback'
import { Badge } from '../../components/Workspace'
import { useApiResource } from '../../hooks/use-api-resource'
import { useSave } from '../../hooks/use-save'
import type { Company } from '../companies/CompanyPages'
import { PasswordForm } from './PasswordForm'
import '../planning/planning.css'

type S = components['schemas']
type Reveal = (what: string, value: string) => void
const when = (value: string | null) => value ? shortDateTime(value) : 'never'

export function DeveloperPage({ client, company }: { client: ApiClient; company: Company }) {
  const [secret, setSecret] = useState<{ what: string; value: string }>()
  const reveal: Reveal = (what, value) => setSecret({ what, value })
  return <section className="projects-page"><div className="page-heading"><div><h1>API &amp; webhooks</h1><p className="muted">Connect other tools to {company.name}. A key acts as the person who created it and can never see more than they can.</p></div></div>
    {secret && <Secret key={secret.value} {...secret} onDone={() => setSecret(undefined)} />}
    <div className="settings-grid"><Keys client={client} reveal={reveal} /><Hooks client={client} reveal={reveal} /></div>
  </section>
}
function Keys({ client, reveal }: { client: ApiClient; reveal: Reveal }) {
  const { result, retry } = useApiResource<S['ApiKeyListDto']>(client, '/api-keys')
  const [opened] = useState(() => Date.now()), [name, setName] = useState(''), [scope, setScope] = useState('Read'), [days, setDays] = useState('90')
  const row = (key: S['ApiKeyDto']) => {
    const active = !key.revokedAtUtc && new Date(key.expiresAtUtc).getTime() > opened
    return <li key={key.id}><div className="settings-row"><div><strong>{key.name}</strong><span className="muted"><code>{key.prefix}&hellip;</code> Last used: {when(key.lastUsedAtUtc)}. {key.revokedAtUtc ? 'Revoked ' + when(key.revokedAtUtc) : (active ? 'Expires ' : 'Expired ') + when(key.expiresAtUtc)}</span></div>
      <div className="row-buttons"><Badge value={active ? 'owner' : 'removed'}>{key.revokedAtUtc ? 'Revoked' : !active ? 'Expired' : key.scope === 'Read' ? 'Read only' : 'Read and write'}</Badge>{active && <Remove verb="Revoke" name={key.name} run={async signal => { await client.request({ url: '/api-keys/' + key.id, method: 'delete', signal }); if (!signal.aborted) retry() }} />}</div></div></li>
  }
  return <section className="panel" aria-labelledby="keys-title"><h2 id="keys-title">API keys</h2>
    {result.status === 'loading' ? <p role="status">Loading API keys...</p> : result.status === 'error' ? <RetryError message={result.error.message} retry={retry} /> : result.data.items.length === 0 ? <p className="muted">No keys yet.</p> : <ul className="settings-list">{result.data.items.map(row)}</ul>}
    <h3>Create a key</h3><PasswordForm id="key" button="Create key" pendingLabel="Creating key..." ready={!!name.trim()} onSubmit={async (password, signal) => {
      const created = await client.request<S['CreatedApiKeyDto']>({ url: '/api-keys', method: 'post', data: { name: name.trim(), scope, expiresInDays: Number(days), password }, signal })
      if (!signal.aborted) { reveal('API key for ' + created.key.name, created.secret); setName(''); retry() }
    }}><div className="form-field"><label htmlFor="key-name">What is it for?</label><input id="key-name" required maxLength={80} value={name} placeholder="For example: weekly report" onChange={event => setName(event.target.value)} /></div>
      <div className="field-pair"><div className="form-field"><label htmlFor="key-scope">Access</label><select id="key-scope" value={scope} onChange={event => setScope(event.target.value)}><option value="Read">Read only</option><option value="Write">Read and write</option></select></div><div className="form-field"><label htmlFor="key-days">Expires after</label><select id="key-days" value={days} onChange={event => setDays(event.target.value)}>{[30, 90, 180, 365].map(value => <option key={value} value={value}>{value} days</option>)}</select></div></div></PasswordForm></section>
}
function Hooks({ client, reveal }: { client: ApiClient; reveal: Reveal }) {
  const { result, retry } = useApiResource<S['WebhookListDto']>(client, '/webhooks'), [url, setUrl] = useState('')
  const row = (hook: S['WebhookDto']) => <li key={hook.id}><div className="settings-row"><div><strong className="break">{hook.url}</strong><span className="muted">{hook.lastDeliveryAtUtc ? 'Last delivery ' + when(hook.lastDeliveryAtUtc) + ': ' + (hook.lastDeliveryState ?? 'unknown').toLowerCase() + (hook.lastStatusCode ? ' (' + hook.lastStatusCode + ')' : '') : 'No deliveries yet'}{hook.disabledReason ? '. Turned off: ' + hook.disabledReason : ''}</span></div>
    <div className="row-buttons"><Badge value={hook.enabled ? 'done' : 'removed'}>{hook.enabled ? 'On' : 'Off'}</Badge><Remove verb="Delete" name={hook.url} run={async signal => { await client.request({ url: '/webhooks/' + hook.id, method: 'delete', signal }); if (!signal.aborted) retry() }} /></div></div></li>
  return <section className="panel" aria-labelledby="hooks-title"><h2 id="hooks-title">Webhooks</h2>
    {result.status === 'loading' ? <p role="status">Loading webhooks...</p> : result.status === 'error' ? <RetryError message={result.error.message} retry={retry} /> : result.data.items.length === 0 ? <p className="muted">A webhook tells another system that something changed. It sends identifiers only, never titles or comments.</p> : <ul className="settings-list">{result.data.items.map(row)}</ul>}
    <h3>Add a webhook</h3><PasswordForm id="hook" button="Add webhook" pendingLabel="Adding webhook..." ready={!!url.trim()} onSubmit={async (password, signal) => {
      const created = await client.request<S['CreatedWebhookDto']>({ url: '/webhooks', method: 'post', data: { url: url.trim(), password }, signal })
      if (!signal.aborted) { reveal('Signing secret for ' + created.webhook.url, created.secret); setUrl(''); retry() }
    }}><div className="form-field"><label htmlFor="hook-url">Address</label><input id="hook-url" type="url" required maxLength={500} value={url} placeholder="https://example.com/taskflow" onChange={event => setUrl(event.target.value)} /><p className="field-hint">Public https:// addresses only. Each delivery is signed so you can check it came from TaskFlow.</p></div></PasswordForm></section>
}
function Secret({ what, value, onDone }: { what: string; value: string; onDone: () => void }) {
  const [copied, setCopied] = useState('')
  const copy = async () => { try { await navigator.clipboard.writeText(value); setCopied('Copied.') } catch { setCopied('Select the text and copy it yourself.') } }
  return <div className="notice secret" role="status"><strong>{what}</strong><p>Copy it now. For your safety it is shown only once.</p><code>{value}</code><div className="form-actions"><button type="button" className="button primary small" onClick={() => void copy()}>Copy</button><button type="button" className="button subtle small" onClick={onDone}>I have saved it</button><span>{copied}</span></div></div>
}
function Remove({ verb, name, run }: { verb: string; name: string; run: (signal: AbortSignal) => Promise<void> }) {
  const [sure, setSure] = useState(false), { pending, error, run: save } = useSave()
  if (!sure) return <button type="button" className="button subtle small" aria-label={verb + ' ' + name} onClick={() => setSure(true)}>{verb}</button>
  return <><button type="button" className="button subtle small" autoFocus disabled={pending} onClick={() => setSure(false)}>Keep</button><button type="button" className="button danger small" aria-label={'Confirm: ' + verb.toLowerCase() + ' ' + name} disabled={pending} onClick={() => void save(run)}>Confirm: {verb.toLowerCase()}</button>{error && <p className="field-error" role="alert">{error}</p>}</>
}
