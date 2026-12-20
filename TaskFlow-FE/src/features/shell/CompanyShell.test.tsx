import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, useLocation } from 'react-router-dom'
import type { InternalAxiosRequestConfig } from 'axios'
import { afterEach, describe, expect, it, vi } from 'vitest'
import App from '../../App'
import { createApiClient } from '../../api/client'
import { profile, reply, server } from '../../test/server'

const task = (id: string, title: string) => ({ id, projectId: '41', title, description: null, status: 'ToDo', priority: 'Medium', assigneeId: null, dueDateUtc: null, createdAtUtc: '2026-12-01T08:00:00Z', updatedAtUtc: '2026-12-01T08:00:00Z', version: '1' })
function Location() { return <output aria-label="Current route">{useLocation().pathname}</output> }
function setup(role = 'Owner', path = '/companies/1/work') {
  const auth = server(true), state = { writes: [] as InternalAxiosRequestConfig[], reads: [] as string[], writeStatus: 201, work: [task('7', 'Plan the launch')] }
  const client = createApiClient(async c => {
    if (c.url?.startsWith('/auth/')) return auth.adapter(c)
    if (c.url === '/workspaces/1') return reply(c, 200, { id: '1', name: 'Studio', role })
    if (c.method === 'post') { state.writes.push(c); return state.writeStatus === 201 ? reply(c, 201, { ...task('99', JSON.parse(c.data).title) }) : reply(c, state.writeStatus, { errors: { title: ['Use a shorter title.'] } }) }
    const url = new URL(c.url!, 'https://example.test'); state.reads.push(c.url!)
    if (url.pathname === '/projects') return reply(c, 200, { items: [{ id: '41', name: 'Website', ownerId: profile.id }], page: 1, pageSize: 20, totalCount: 1, totalPages: 1 })
    if (url.pathname === '/work') { const items = state.work.map(item => ({ task: item, projectName: 'Website', assigneeName: null })); return reply(c, 200, { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1, counts: { open: 1, due: 0, overdue: 0, completed: 0, total: 1 }, asOfUtc: '2026-12-20T08:00:00Z', dueThroughUtc: '2026-12-27T08:00:00Z' }) }
    return reply(c, 404, {})
  })
  render(<MemoryRouter initialEntries={[path]}><App client={client} companiesEnabled lifecycleEnabled invitationsEnabled /><Location /></MemoryRouter>)
  return { state, user: userEvent.setup() }
}
afterEach(() => { vi.unstubAllEnvs(); localStorage.clear(); document.documentElement.removeAttribute('data-theme') })

describe('company shell', () => {
  it('has one navigation, marks one current page and names the open company', async () => {
    setup(); await screen.findByRole('link', { name: 'Plan the launch' })
    expect(screen.getAllByRole('navigation', { name: /navigation/i })).toHaveLength(1)
    const nav = screen.getByRole('navigation', { name: 'Main navigation' })
    expect(within(nav).getAllByRole('link').filter(link => link.getAttribute('aria-current') === 'page').map(link => link.textContent)).toEqual(['My work'])
    expect(within(nav).getByRole('link', { name: /Studio.*Owner.*Switch company/ })).toHaveAttribute('href', '/companies')
    expect(within(nav).getByRole('link', { name: 'Company audit' })).toBeInTheDocument()
  })
  it('shows a member only the destinations that role can use', async () => {
    vi.stubEnv('VITE_PLATFORM_ENABLED', 'true'); vi.stubEnv('VITE_INTEGRATIONS_ENABLED', 'true')
    setup('Member'); await screen.findByRole('link', { name: 'Team & access' })
    for (const name of ['Company audit', 'Policy & capacity', 'Plan & data', 'API & webhooks', 'Invitations']) expect(screen.queryByRole('link', { name })).not.toBeInTheDocument()
  })
  it('shows plan and API pages to managers only when their flags are on', async () => {
    setup(); await screen.findByRole('link', { name: 'Company audit' }); expect(screen.queryByRole('link', { name: 'Plan & data' })).not.toBeInTheDocument()
  })
  it('opens and closes the small-screen menu with a labelled button and Escape', async () => {
    const { user } = setup(), menu = await screen.findByRole('button', { name: 'Menu' })
    expect(menu).toHaveAttribute('aria-expanded', 'false'); await user.click(menu); expect(menu).toHaveAttribute('aria-expanded', 'true')
    await user.keyboard('{Escape}'); expect(menu).toHaveAttribute('aria-expanded', 'false'); expect(menu).toHaveFocus()
  })
  it('remembers a theme choice and can follow the device again', async () => {
    const { user } = setup(); await screen.findByRole('link', { name: 'Plan the launch' }); await user.click(screen.getByRole('button', { name: 'Dark theme' }))
    expect(document.documentElement).toHaveAttribute('data-theme', 'dark'); expect(localStorage.getItem('taskflow.theme')).toBe('dark')
    await user.click(screen.getByRole('button', { name: 'Match device theme' })); expect(document.documentElement).not.toHaveAttribute('data-theme'); expect(localStorage.getItem('taskflow.theme')).toBeNull()
  })
})
describe('command palette', () => {
  it('opens with the keyboard, searches authorized work and opens the chosen task', async () => {
    const { state, user } = setup(); await screen.findByRole('link', { name: 'Plan the launch' }); state.reads.length = 0
    await user.keyboard('{Control>}k{/Control}')
    const input = await screen.findByRole('combobox', { name: /Search tasks/ }); await waitFor(() => expect(input).toHaveFocus())
    await user.type(input, 'launch')
    const option = await screen.findByRole('option', { name: /Plan the launch/ }); expect(option).toHaveTextContent('Website')
    expect(state.reads.some(url => url.startsWith('/work?assignment=all&queue=all&pageSize=20&search=launch'))).toBe(true)
    while (input.getAttribute('aria-activedescendant') !== 'command-task-7') await user.keyboard('{ArrowDown}')
    await user.keyboard('{Enter}')
    await waitFor(() => expect(screen.getByLabelText('Current route')).toHaveTextContent('/companies/1/tasks/7')); expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  it('does not search for one letter and closes with Escape', async () => {
    const { state, user } = setup(); await screen.findByRole('link', { name: 'Plan the launch' }); await user.click(screen.getByRole('button', { name: /^Search/ }))
    const input = await screen.findByRole('combobox', { name: /Search tasks/ }); state.reads.length = 0; await user.type(input, 'l')
    expect(screen.getByText('Type one more letter to search tasks and projects.')).toBeInTheDocument(); await new Promise(resolve => setTimeout(resolve, 250)); expect(state.reads).toHaveLength(0)
    await user.keyboard('{Escape}'); await waitFor(() => expect(screen.queryByRole('combobox', { name: /Search tasks/ })).not.toBeInTheDocument())
  })
})
describe('quick add', () => {
  it('needs only a title, assigns to me and refreshes the open list', async () => {
    const { state, user } = setup(); await screen.findByRole('link', { name: 'Plan the launch' })
    await user.click(screen.getByRole('button', { name: 'Add task' })); const dialog = await screen.findByRole('dialog', { name: 'New task' })
    await within(dialog).findByRole('option', { name: 'Website' }); expect(within(dialog).getByRole('button', { name: 'Add task' })).toBeDisabled()
    await user.type(within(dialog).getByLabelText('What needs to be done?'), '  Call the printer  '); const before = state.reads.filter(url => url.startsWith('/work')).length
    await user.click(within(dialog).getByRole('button', { name: 'Add task' }))
    expect(await screen.findByText('Call the printer')).toBeInTheDocument(); expect(state.writes).toHaveLength(1)
    expect(state.writes[0].url).toBe('/projects/41/tasks'); expect(JSON.parse(state.writes[0].data)).toEqual({ title: 'Call the printer', description: null, priority: 'Medium', assigneeId: profile.id, dueDateUtc: null })
    await waitFor(() => expect(state.reads.filter(url => url.startsWith('/work')).length).toBe(before + 1))
  })
  it('keeps the draft after a rejected save and never retries it', async () => {
    const { state, user } = setup(); state.writeStatus = 400; await user.click(await screen.findByRole('button', { name: 'Add task' })); const dialog = await screen.findByRole('dialog')
    await within(dialog).findByRole('option', { name: 'Website' }); await user.type(within(dialog).getByLabelText('What needs to be done?'), 'Draft'); await user.click(within(dialog).getByRole('button', { name: 'Add task' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Use a shorter title.'); expect(within(dialog).getByLabelText('What needs to be done?')).toHaveValue('Draft'); expect(state.writes).toHaveLength(1)
  })
  it('is not offered to guests', async () => { setup('Guest'); await screen.findByRole('button', { name: /^Search/ }); expect(screen.queryByRole('button', { name: 'Add task' })).not.toBeInTheDocument() })
})
