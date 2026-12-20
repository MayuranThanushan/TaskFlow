import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import type { InternalAxiosRequestConfig } from 'axios'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '../../App'
import { createApiClient } from '../../api/client'
import { reply, server } from '../../test/server'

const limits = { apiKeys: 5, members: 25, projects: 10, projectTasks: 500, retainedProjects: 20, retainedTasks: 2000, storageBytes: 1024 ** 3, tasks: 1000, webhooks: 3 }
const basePlan = { plan: 'Team', catalogVersion: '1', state: 'Active', graceEndsAtUtc: null as string | null, readOnly: false, limits, usage: { ...limits, projects: 10, tasks: 20, members: 21, storageBytes: 0, apiKeys: 0, webhooks: 0 }, closure: null as { requestedAtUtc: string; purgeAfterUtc: string } | null, operatorActions: [] as object[], isOwner: true }
function setup(path: string, role = 'Owner', plan: Partial<typeof basePlan> = {}) {
  const auth = server(true), state = { writes: [] as InternalAxiosRequestConfig[], status: 200, plan: { ...basePlan, isOwner: role === 'Owner', ...plan } }
  const client = createApiClient(async c => {
    if (c.url?.startsWith('/auth/')) return auth.adapter(c)
    if (c.url === '/workspaces/1') return reply(c, 200, { id: '1', name: 'Studio', role })
    if (c.method !== 'get') {
      state.writes.push(c); if (state.status !== 200) return reply(c, state.status, {})
      if (c.url === '/closure') { state.plan = { ...state.plan, readOnly: c.method === 'post', closure: c.method === 'post' ? { requestedAtUtc: '2026-12-20T00:00:00Z', purgeAfterUtc: '2027-01-19T00:00:00Z' } : null }; return reply(c, 204, null) }
      if (c.url === '/api-keys') return reply(c, 200, { key: { id: '2', name: 'Report', prefix: 'tfk_abcd' }, secret: 'tfk_synthetic' })
      return reply(c, 204, null)
    }
    if (c.url === '/plan') return reply(c, 200, state.plan)
    if (c.url === '/api-keys') return reply(c, 200, { items: [{ id: '1', name: 'Old sync', prefix: 'tfk_old1', scope: 'Read', createdByUserId: '1', createdAtUtc: '2026-12-01T00:00:00Z', expiresAtUtc: '2099-01-01T00:00:00Z', lastUsedAtUtc: null, revokedAtUtc: null }] })
    if (c.url === '/webhooks') return reply(c, 200, { items: [] })
    return reply(c, 404, {})
  })
  render(<MemoryRouter initialEntries={['/companies/1' + path]}><App client={client} companiesEnabled lifecycleEnabled /></MemoryRouter>)
  return { state, user: userEvent.setup() }
}
beforeEach(() => { vi.stubEnv('VITE_PLATFORM_ENABLED', 'true'); vi.stubEnv('VITE_INTEGRATIONS_ENABLED', 'true') })
afterEach(() => vi.unstubAllEnvs())

describe('plan and data', () => {
  it('states limits in words as well as colour', async () => {
    setup('/plan'); expect(await screen.findByRole('heading', { name: 'Team plan' })).toBeInTheDocument(); expect(screen.getByText('Limit reached')).toBeInTheDocument(); expect(screen.getByText('Nearly full')).toBeInTheDocument(); expect(screen.getByText(/Nobody from the TaskFlow team has acted/)).toBeInTheDocument()
  })
  it('requires the exact company name and password before closing, then offers the way back', async () => {
    const { state, user } = setup('/plan'), button = await screen.findByRole('button', { name: 'Request closure' }), panel = within(button.closest('section')!)
    await user.type(panel.getByLabelText('Your current password'), 'SyntheticPassword123!'); await user.type(panel.getByLabelText(/to confirm/), 'studio'); expect(button).toBeDisabled(); await user.clear(panel.getByLabelText(/to confirm/)); await user.type(panel.getByLabelText(/to confirm/), 'Studio'); await user.click(button)
    expect(await screen.findByRole('heading', { name: 'Closure requested' })).toBeInTheDocument(); expect(screen.getByText('This company is read-only.')).toBeInTheDocument(); expect(JSON.parse(state.writes[0].data)).toEqual({ companyName: 'Studio', password: 'SyntheticPassword123!' }); expect(screen.getByRole('button', { name: 'Keep this company' })).toBeInTheDocument()
  })
  it('clears the password after a refused action and does not retry', async () => {
    const { state, user } = setup('/plan'); state.status = 403; const button = await screen.findByRole('button', { name: 'Download export' }), panel = within(button.closest('section')!)
    await user.type(panel.getByLabelText('Your current password'), 'wrong'); await user.click(button); expect(await panel.findByRole('alert')).toBeInTheDocument(); expect(panel.getByLabelText('Your current password')).toHaveValue(''); expect(state.writes).toHaveLength(1)
  })
  it('keeps export and closure away from an admin', async () => { setup('/plan', 'Admin'); await screen.findByRole('heading', { name: 'Team plan' }); expect(screen.queryByRole('button', { name: 'Download export' })).not.toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Request closure' })).not.toBeInTheDocument() })
})
describe('API keys and webhooks', () => {
  it('shows a new key once and removes it from the page on request', async () => {
    const { state, user } = setup('/developer'), button = await screen.findByRole('button', { name: 'Create key' }), panel = within(button.closest('section')!)
    await user.type(panel.getByLabelText('What is it for?'), 'Report'); await user.type(panel.getByLabelText('Your current password'), 'SyntheticPassword123!'); await user.click(button)
    expect(await screen.findByText('tfk_synthetic')).toBeInTheDocument(); expect(JSON.parse(state.writes[0].data)).toEqual({ name: 'Report', scope: 'Read', expiresInDays: 90, password: 'SyntheticPassword123!' })
    await user.click(screen.getByRole('button', { name: 'I have saved it' })); expect(screen.queryByText('tfk_synthetic')).not.toBeInTheDocument()
  })
  it('confirms before revoking a key', async () => {
    const { state, user } = setup('/developer'); await user.click(await screen.findByRole('button', { name: 'Revoke Old sync' })); expect(state.writes).toHaveLength(0); await user.click(screen.getByRole('button', { name: 'Confirm: revoke Old sync' })); await waitFor(() => expect(state.writes[0]).toMatchObject({ method: 'delete', url: '/api-keys/1' }))
  })
})
