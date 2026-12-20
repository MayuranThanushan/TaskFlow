import { useEffect, useRef } from 'react'
import type { ReactNode } from 'react'

// Native modal dialog: the browser makes the page behind it inert and returns focus on close.
export function Modal({ labelledBy, className = '', onClose, busy = false, children }: { labelledBy: string; className?: string; onClose: () => void; busy?: boolean; children: ReactNode }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const node = dialog.current, opener = document.activeElement as HTMLElement | null
    if (node && !node.open) { if (typeof node.showModal === 'function') node.showModal(); else node.setAttribute('open', '') }
    node?.querySelector<HTMLElement>('[data-autofocus]')?.focus()
    return () => { if (node?.open && typeof node.close === 'function') node.close(); if (opener?.isConnected) opener.focus() }
  }, [])
  return <dialog ref={dialog} className={'modal ' + className} aria-labelledby={labelledBy}
    onCancel={event => { event.preventDefault(); if (!busy) onClose() }}
    onKeyDown={event => { if (event.key === 'Escape' && !busy) { event.preventDefault(); onClose() } }}
    onMouseDown={event => { if (event.target === event.currentTarget && !busy) onClose() }}>
    <div className="modal-body">{children}</div>
  </dialog>
}
