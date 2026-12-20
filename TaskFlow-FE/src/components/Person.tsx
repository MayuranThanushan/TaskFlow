import type { ReactNode } from 'react'
/** Initial only, so people are easy to tell apart without loading a picture from anywhere. */
export function Avatar({ name }: { name: string }) { return <span className="person-avatar" aria-hidden="true">{name.slice(0, 1).toUpperCase()}</span> }
/** Rare or risky actions stay one step away and always name what they affect. */
export function Manage({ label = 'Manage', about, children }: { label?: string; about?: string; children: ReactNode }) {
  return <details className="manage"><summary>{label}{about && <span className="sr-only"> access for {about}</span>}</summary><div className="manage-body">{children}</div></details>
}
