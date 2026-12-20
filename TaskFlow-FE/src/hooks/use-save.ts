import { useCallback, useEffect, useRef, useState } from 'react'
import { problemText } from '../api/problem'
// One write at a time, never retried, and ignored after the screen closes.
export function useSave() {
  const [pending, setPending] = useState(false), [error, setError] = useState('')
  const lock = useRef(false), abort = useRef<AbortController | null>(null)
  useEffect(() => { const controller = new AbortController(); abort.current = controller; return () => controller.abort() }, [])
  const run = useCallback(async (work: (signal: AbortSignal) => Promise<void>) => {
    if (lock.current) return false
    const signal = abort.current!.signal
    lock.current = true; setPending(true); setError('')
    try { await work(signal); return true }
    catch (failure) { if (!signal.aborted) setError(problemText(failure)); return false }
    finally { lock.current = false; if (!signal.aborted) setPending(false) }
  }, [])
  return { pending, error, setError, run }
}
