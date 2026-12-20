import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import type { InternalAxiosRequestConfig } from 'axios'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '../../App'
import { createApiClient } from '../../api/client'
import { profile, reply, server } from '../../test/server'
import { dayKey, monthOf, monthWeeks, shiftMonth } from './calendar'
import { fileSize } from './file-size'
import type { ProjectPlan, TaskPlan } from './types'

const label = { id: '5', name: 'Design', color: 'violet', version: '1' }, milestone = { id: '6', name: 'Public launch', dueDate: '2026-12-24', completedAtUtc: null, totalTasks: 4, completedTasks: 1, version: '2' }
const task = { id: '7', projectId: '41', title: 'Build home page', description: null, status: 'InProgress', priority: 'High', assigneeId: profile.id, dueDateUtc: '2026-12-22T11:00:00Z', createdAtUtc: '2026-12-01T08:00:00Z', updatedAtUtc: '2026-12-01T08:00:00Z', version: '1' }
function setup(path: string, options: { canWrite?: boolean; status?: number } = {}) {
  const canWrite = options.canWrite ?? true, auth = server(true)
  const plan: TaskPlan = { taskId: '7', labels: [label], milestone: null, checklist: [{ id: '1', text: 'Check contrast', isDone: false, version: '3' }], parent: null, subtasks: [], blockedBy: [{ linkId: '2', taskId: '8', title: 'Write copy', status: 'ToDo' }], blocks: [], related: [], recurrence: null, canWrite }
  const project: ProjectPlan = { labels: [label], milestones: [milestone], wipLimit: 1, settingsVersion: '4', canWrite }
  const files = { canUpload: canWrite, items: [{ id: '3', fileName: 'brief.pdf', contentType: 'application/pdf', sizeBytes: 2048, state: 'Available', uploaderId: '1', uploaderName: 'Maya', createdAtUtc: '2026-12-01T08:00:00Z', canDelete: true, version: '1' }, { id: '4', fileName: 'logo.png', contentType: 'image/png', sizeBytes: 10, state: 'Quarantined', uploaderId: '1', uploaderName: 'Maya', createdAtUtc: '2026-12-01T08:00:00Z', canDelete: false, version: '1' }] }
  const state = { writes: [] as InternalAxiosRequestConfig[], status: options.status ?? 200, reads: [] as string[] }
  const client = createApiClient(async c => {
    if (c.url?.startsWith('/auth/')) return auth.adapter(c)
    if (c.url === '/workspaces/1') return reply(c, 200, { id: '1', name: 'Studio', role: canWrite ? 'Owner' : 'Guest' })
    const url = new URL(c.url!, 'https://example.test'), at = url.pathname
    if (c.method !== 'get') {
      state.writes.push(c); if (state.status !== 200) return reply(c, state.status, { code: 'resource.conflict' })
      if (at.startsWith('/tasks/7/checklist')) return reply(c, 200, { ...plan, checklist: [{ ...plan.checklist[0], isDone: true, version: '4' }] })
      if (at === '/projects/41/labels') return reply(c, 200, { ...project, labels: [label, { id: '9', version: '1', ...JSON.parse(c.data) }] })
      if (at.startsWith('/tasks/7/attachments')) return c.method === 'delete' ? reply(c, 204, null) : reply(c, 200, files)
      return reply(c, 200, at.startsWith('/tasks/') ? plan : project)
    }
    state.reads.push(c.url!)
    if (at === '/tasks/7') return reply(c, 200, task)
    if (at === '/tasks/7/plan') return reply(c, 200, plan)
    if (at === '/tasks/7/attachments') return reply(c, 200, files)
    if (at === '/projects/41') return reply(c, 200, { id: '41', name: 'Website', description: null, ownerId: canWrite ? profile.id : '2', version: '1', createdAtUtc: '2026-12-01T08:00:00Z', updatedAtUtc: '2026-12-01T08:00:00Z', totalTasks: 2, completedTasks: 0, progressPercentage: 0 })
    if (at === '/projects/41/members') return reply(c, 200, { items: [{ userId: profile.id, displayName: 'Alex', role: canWrite ? 'Owner' : 'Viewer' }] })
    if (at === '/projects/41/planning') return reply(c, 200, project)
    if (at === '/projects/41/planning/tasks') return reply(c, 200, { items: [{ taskId: '7', labelIds: ['5'], milestoneId: '6', parentTaskId: null, checklistDone: 1, checklistTotal: 3, subtasksDone: 0, subtasksTotal: 0, openBlockers: 2, recurring: true }] })
    if (at === '/projects/41/calendar') return reply(c, 200, { tasks: [{ id: '7', title: 'Build home page', status: 'InProgress', priority: 'High', dueDateUtc: '2026-12-22T11:00:00Z' }], milestones: [milestone] })
    if (at === '/projects/41/board') return reply(c, 200, { projectId: '41', totalCount: 2, columns: [{ status: 'ToDo', totalCount: 0 }, { status: 'InProgress', totalCount: 2 }, { status: 'Done', totalCount: 0 }] })
    if (at.includes('/columns/')) { const items = at.endsWith('InProgress') ? [task, { ...task, id: '8', title: 'Write copy' }] : []; return reply(c, 200, { items, totalCount: items.length, totalPages: 1, page: 1, pageSize: 20 }) }
    if (at === '/projects/41/tasks') return reply(c, 200, { items: [task, { ...task, id: '8', title: 'Write copy' }, { ...task, id: '10', title: 'Order photos' }], totalCount: 3, totalPages: 1, page: 1, pageSize: 20 })
    return reply(c, 404, {})
  })
  render(<MemoryRouter initialEntries={['/companies/1' + path]}><App client={client} companiesEnabled lifecycleEnabled /></MemoryRouter>)
  return { state, user: userEvent.setup(), body: () => JSON.parse(state.writes[0].data) }
}
beforeEach(() => { vi.stubEnv('VITE_PLANNING_ENABLED', 'true'); vi.stubEnv('VITE_ATTACHMENTS_ENABLED', 'true') })
afterEach(() => vi.unstubAllEnvs())

describe('task planning', () => {
  it('ticks a checklist item with its version and shows the returned plan', async () => {
    const { state, user, body } = setup('/tasks/7'); await user.click(await screen.findByRole('checkbox', { name: 'Check contrast' }))
    await waitFor(() => expect(screen.getByRole('checkbox', { name: 'Check contrast' })).toBeChecked())
    expect(state.writes).toHaveLength(1); expect(state.writes[0]).toMatchObject({ method: 'put', url: '/tasks/7/checklist/1' }); expect(body()).toEqual({ text: 'Check contrast', isDone: true, expectedVersion: '3' }); expect(screen.getByText('1 of 1 done')).toBeInTheDocument()
  })
  it('explains an open dependency without blocking work and links only other tasks', async () => {
    const { user, body } = setup('/tasks/7'); expect(await screen.findByText(/Waiting for 1 task to finish/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Link a task' })); const form = screen.getByRole('group', { name: 'Link a task' })
    expect(await within(form).findByRole('button', { name: 'Order photos' })).toBeInTheDocument(); expect(within(form).queryByRole('button', { name: 'Write copy' })).not.toBeInTheDocument(); expect(within(form).queryByRole('button', { name: 'Build home page' })).not.toBeInTheDocument()
    await user.selectOptions(within(form).getByLabelText('The other task is'), 'BlockedBy'); await user.click(within(form).getByRole('button', { name: 'Order photos' }))
    await waitFor(() => expect(body()).toEqual({ kind: 'BlockedBy', targetTaskId: '10' }))
  })
  it('keeps the shown plan after a conflict, offers a reload and does not retry', async () => {
    const { state, user } = setup('/tasks/7', { status: 409 }); await user.click(await screen.findByRole('checkbox', { name: 'Check contrast' }))
    expect(await screen.findByText(/This record changed/)).toBeInTheDocument(); expect(screen.getByRole('checkbox', { name: 'Check contrast' })).not.toBeChecked(); expect(screen.getByRole('button', { name: 'Reload plan' })).toBeInTheDocument(); expect(state.writes).toHaveLength(1)
  })
  it('gives viewers the plan without editing controls', async () => {
    setup('/tasks/7', { canWrite: false }); expect(await screen.findByRole('checkbox', { name: 'Check contrast' })).toBeDisabled()
    for (const name of ['Link a task', 'Edit labels', 'Set up', 'Add file', 'Remove Check contrast']) expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
  })
  it('sends a repeat rule in the device timezone with a creation version', async () => {
    const { user, body } = setup('/tasks/7'); await user.click(await screen.findByRole('button', { name: 'Set up' })); await user.selectOptions(screen.getByLabelText('Period'), 'Monthly'); await user.click(screen.getByRole('button', { name: 'Save repeat' }))
    await waitFor(() => expect(body()).toMatchObject({ frequency: 'Monthly', interval: 1, endsOn: null, expectedVersion: '0', anchorDate: dayKey(new Date('2026-12-22T11:00:00Z')), timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone }))
  })
  it('links only files that passed the check and confirms deletion', async () => {
    const { state, user } = setup('/tasks/7'); expect(await screen.findByRole('link', { name: 'brief.pdf' })).toHaveAttribute('href', '/api/v2/workspaces/1/tasks/7/attachments/3/content'); expect(screen.queryByRole('link', { name: 'logo.png' })).not.toBeInTheDocument(); expect(screen.getByText(/waiting for a safety check/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Delete brief.pdf' })); expect(state.writes).toHaveLength(0); await user.click(screen.getByRole('button', { name: 'Delete file' })); await waitFor(() => expect(screen.queryByRole('link', { name: 'brief.pdf' })).not.toBeInTheDocument()); expect(state.writes[0].method).toBe('delete')
  })
  it('refuses an oversized file before sending it', async () => {
    const { state, user } = setup('/tasks/7'); const file = new File(['x'], 'big.pdf', { type: 'application/pdf' }); Object.defineProperty(file, 'size', { value: 11 * 1024 * 1024 })
    await user.upload(await screen.findByLabelText('Choose a file to add'), file); expect(await screen.findByText('Files can be up to 10 MB.')).toBeInTheDocument(); expect(state.writes).toHaveLength(0)
  })
})
describe('project planning', () => {
  it('shows planning facts as text on cards and an advisory work-in-progress hint', async () => {
    setup('/projects/41/board'); expect(await screen.findByText('1 over the suggested 1.')).toBeInTheDocument(); expect(await screen.findByText('Blocked by 2')).toBeInTheDocument(); expect(screen.getByText('Design')).toBeInTheDocument(); expect(screen.getByRole('button', { name: 'Move Build home page' })).toBeEnabled(); expect(screen.getByRole('button', { name: 'Add a task' })).toBeInTheDocument()
  })
  it('places deadlines and milestones on local days and moves between months by link', async () => {
    const { user, state } = setup('/projects/41/calendar?month=2026-12'); expect(await screen.findByRole('link', { name: 'Build home page' })).toHaveAttribute('href', '/companies/1/tasks/7'); expect(screen.getByText('Public launch').closest('td')).toHaveTextContent('24')
    await user.click(screen.getByRole('button', { name: 'Next month' })); await waitFor(() => expect(state.reads.filter(url => url.includes('/calendar'))).toHaveLength(2))
  })
  it('creates a label and asks before deleting a milestone', async () => {
    const { state, user, body } = setup('/projects/41/planning'); await user.type(await screen.findByLabelText('New label'), 'Research'); await user.click(screen.getByRole('radio', { name: 'teal' })); await user.click(screen.getByRole('button', { name: 'Add label' }))
    expect(await screen.findByText('Research')).toBeInTheDocument(); expect(body()).toEqual({ name: 'Research', color: 'teal' })
    await user.click(screen.getByRole('button', { name: 'Delete Public launch' })); expect(state.writes).toHaveLength(1); await user.click(screen.getByRole('button', { name: 'Confirm: delete Public launch' })); await waitFor(() => expect(state.writes).toHaveLength(2)); expect(JSON.parse(state.writes[1].data)).toEqual({ expectedVersion: '2' })
  })
  it('hides planning pages when the flag is off', async () => {
    vi.stubEnv('VITE_PLANNING_ENABLED', 'false'); setup('/projects/41/calendar'); expect(await screen.findByRole('heading', { name: 'That company page is not here.' })).toBeInTheDocument()
  })
})
describe('calendar and size helpers', () => {
  it('covers whole Monday-first weeks, rejects bad links and crosses years', () => {
    const december = monthWeeks(new Date(2026, 11, 1)); expect(dayKey(december[0][0])).toBe('2026-11-30'); expect(dayKey(december.at(-1)![6])).toBe('2027-01-03'); expect(monthWeeks(new Date(2026, 1, 1))).toHaveLength(5); expect(monthWeeks(new Date(2027, 1, 1))).toHaveLength(4)
    expect(dayKey(monthOf('2026-13', new Date(2026, 4, 9)))).toBe('2026-05-01'); expect(shiftMonth(new Date(2026, 11, 1), 1)).toBe('2027-01'); expect(shiftMonth(new Date(2026, 0, 1), -1)).toBe('2025-12')
  })
  it('uses sizes people recognise', () => { expect([512, 2048, 5 * 1024 ** 2, 2 * 1024 ** 3].map(fileSize)).toEqual(['512 B', '2 KB', '5 MB', '2 GB']) })
})
