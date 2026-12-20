import { useEffect, useRef } from 'react'
const event = 'taskflow:task-created'
export function announceTaskCreated(projectId: string) { window.dispatchEvent(new CustomEvent(event, { detail: projectId })) }
/** Refresh an open list after quick add. Omit the project to hear about every project in the open company. */
export function useTaskCreated(refresh: () => void, projectId?: string) {
  const latest = useRef(refresh)
  useEffect(() => { latest.current = refresh })
  useEffect(() => {
    const listener = (created: Event) => { if (!projectId || (created as CustomEvent<string>).detail === projectId) latest.current() }
    window.addEventListener(event, listener)
    return () => window.removeEventListener(event, listener)
  }, [projectId])
}
