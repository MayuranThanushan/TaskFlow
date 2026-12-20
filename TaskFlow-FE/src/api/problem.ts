import { asApiError } from './client'
// Prefer the server's specific field guidance over the general message.
export function problemText(failure: unknown) { const problem = asApiError(failure); return Object.values(problem.fields).flat().join(' ') || problem.message }
