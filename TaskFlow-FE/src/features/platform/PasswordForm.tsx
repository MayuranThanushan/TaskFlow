import { useState } from 'react'
import type { ReactNode } from 'react'
import { useSave } from '../../hooks/use-save'

/** Sensitive company actions ask for the password again. It is cleared after every attempt. */
export function PasswordForm({ id, button, pendingLabel, danger = false, children, ready = true, onSubmit }: { id: string; button: string; pendingLabel: string; danger?: boolean; children?: ReactNode; ready?: boolean; onSubmit: (password: string, signal: AbortSignal) => Promise<void> }) {
  const [password, setPassword] = useState(''), { pending, error, run } = useSave()
  return <form className="password-form" aria-busy={pending} onSubmit={event => { event.preventDefault(); const value = password; setPassword(''); void run(signal => onSubmit(value, signal)) }}><fieldset disabled={pending}>
    {children}
    <div className="form-field"><label htmlFor={id + '-password'}>Your current password</label><input id={id + '-password'} type="password" autoComplete="current-password" required maxLength={128} value={password} onChange={event => setPassword(event.target.value)} /></div>
    {error && <p className="error-summary" role="alert">{error}</p>}
    <button className={'button ' + (danger ? 'danger' : 'primary')} disabled={!password || !ready}>{pending ? pendingLabel : button}</button>
  </fieldset></form>
}
