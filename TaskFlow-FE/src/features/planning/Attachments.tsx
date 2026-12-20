import { useRef, useState } from 'react'
import type { ApiClient } from '../../api/client'
import type { components } from '../../api/generated'
import { Confirmation, RetryError } from '../../components/Feedback'
import { Icon } from '../../components/Workspace'
import { useApiResource } from '../../hooks/use-api-resource'
import { useSave } from '../../hooks/use-save'
import { fileSize } from './file-size'

type Files = components['schemas']['AttachmentListDto']
type Attached = components['schemas']['AttachmentDto']
const states: Record<string, string> = { Quarantined: 'waiting for a safety check', Rejected: 'blocked by the safety check' }

export function Attachments({ client, taskId }: { client: ApiClient; taskId: string }) {
  const path = '/tasks/' + encodeURIComponent(taskId) + '/attachments'
  const { result, retry } = useApiResource<Files>(client, path)
  const [saved, setSaved] = useState<{ from: unknown; files: Files }>(), [removing, setRemoving] = useState<Attached>(), [notice, setNotice] = useState('')
  const { pending, error, setError, run } = useSave()
  const input = useRef<HTMLInputElement>(null)
  if (result.status === 'loading') return <p role="status">Loading files...</p>
  if (result.status === 'error') return result.error.status === 404 ? null : <RetryError message={result.error.message} retry={retry} />
  const from = result.data, files = saved?.from === from ? saved.files : from
  if (!files.canUpload && !files.items.length) return null
  const upload = (file: File) => {
    setNotice('')
    if (file.size > 10 * 1024 * 1024) { setError('Files can be up to 10 MB.'); return }
    void run(async signal => {
      const data = new FormData(); data.append('file', file)
      const next = await client.request<Files>({ url: path, method: 'post', data, signal, timeout: 120_000 })
      if (!signal.aborted) { setSaved({ from, files: next }); setNotice(file.name + ' was added.') }
    })
  }
  const remove = (file: Attached) => void run(async signal => {
    await client.request({ url: path + '/' + file.id, method: 'delete', data: { expectedVersion: file.version }, signal })
    if (signal.aborted) return
    setSaved({ from, files: { ...files, items: files.items.filter(item => item.id !== file.id) } }); setNotice(file.fileName + ' was deleted.'); setRemoving(undefined)
  })
  return <section className="panel" aria-labelledby="files-title" aria-busy={pending}>
    <div className="panel-heading"><h2 id="files-title">Files</h2>{files.canUpload && <>
      <input ref={input} className="sr-only" type="file" aria-label="Choose a file to add" tabIndex={-1} accept=".png,.jpg,.jpeg,.gif,.webp,.pdf,.docx,.xlsx,.pptx,.txt,.md,.csv" onChange={event => { const file = event.target.files?.[0]; event.target.value = ''; if (file) upload(file) }} />
      <button type="button" className="button subtle small" disabled={pending} onClick={() => input.current?.click()}><Icon name="plus" size={16} />{pending ? 'Working...' : 'Add file'}</button></>}</div>
    {error && <p className="error-summary" role="alert">{error}</p>}{notice && <p className="field-hint" role="status">{notice}</p>}
    {files.items.length === 0 ? <p className="muted">Images, PDF, Office, text and CSV files up to 10 MB. Only people in this project can open them.</p> : <ul className="file-list">{files.items.map(file => <li key={file.id}><Icon name="file" />
      <span className="file-name">{file.state === 'Available' ? <a href={'/api/v2/workspaces/' + client.resourceKey.slice('workspace:'.length) + path + '/' + file.id + '/content'} download={file.fileName}>{file.fileName}</a> : <span>{file.fileName}</span>}<small>{fileSize(file.sizeBytes)}, {states[file.state] ?? 'added by ' + file.uploaderName}</small></span>
      {file.canDelete && <button type="button" className="icon-button" disabled={pending} aria-label={'Delete ' + file.fileName} onClick={() => setRemoving(file)}><Icon name="close" size={16} /></button>}</li>)}</ul>}
    {removing && <Confirmation id="delete-file" headingLevel={3} title={'Delete ' + removing.fileName + '?'} pending={pending} cancelLabel="Keep file" confirmLabel="Delete file" pendingLabel="Deleting file..." onCancel={() => setRemoving(undefined)} onConfirm={() => remove(removing)}><p>Everyone in this project loses access to it.</p></Confirmation>}
  </section>
}
