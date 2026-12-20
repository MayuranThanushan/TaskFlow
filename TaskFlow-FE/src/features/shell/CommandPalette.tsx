import { useEffect, useMemo, useState } from 'react'
import type { KeyboardEvent } from 'react'
import type { ApiClient } from '../../api/client'
import { Icon } from '../../components/Workspace'
import { Modal } from '../../components/Modal'
import { setTheme } from '../../theme'
import { useNavigate } from '../companies/navigation'
import type { ProjectPage } from '../projects/types'
import type { WorkPage } from '../work/work-query'

export type Command = { id: string; group: 'Go to' | 'Actions' | 'Projects' | 'Tasks'; label: string; hint?: string; icon: string; run: () => void }
const groups = ['Projects', 'Tasks', 'Actions', 'Go to'] as const
type Found = { query: string; items: Command[]; failed: boolean }

/** Search and jump. Results come from the same authorized project and work queries as the pages. */
export function CommandPalette({ client, pages, onQuickAdd, onClose }: { client: ApiClient; pages: { to: string; label: string; icon: string }[]; onQuickAdd?: () => void; onClose: () => void }) {
  const navigate = useNavigate()
  const [text, setText] = useState(''), [active, setActive] = useState(0), [found, setFound] = useState<Found>({ query: '', items: [], failed: false })
  const query = text.trim()
  const fixed = useMemo<Command[]>(() => [
    ...(onQuickAdd ? [{ id: 'new-task', group: 'Actions' as const, label: 'New task', hint: 'Add a task to any project', icon: 'plus', run: onQuickAdd }] : []),
    ...pages.map(page => ({ id: 'go-' + page.to, group: 'Go to' as const, label: page.label, icon: page.icon, run: () => void navigate(page.to) })),
    ...([['light', 'Use light theme', 'sun'], ['dark', 'Use dark theme', 'moon'], ['system', 'Match device theme', 'device']] as const).map(([value, label, icon]) => ({ id: 'theme-' + value, group: 'Actions' as const, label, icon, run: () => setTheme(value) })),
  // Navigation closes over the current company only, which remounts this component.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  ], [pages, onQuickAdd])
  useEffect(() => {
    if (query.length < 2) return
    const controller = new AbortController()
    const timer = window.setTimeout(() => {
      const search = encodeURIComponent(query)
      void Promise.allSettled([
        client.request<ProjectPage>({ url: '/projects?pageSize=5&search=' + search, signal: controller.signal }),
        client.request<WorkPage>({ url: '/work?assignment=all&queue=all&pageSize=20&search=' + search, signal: controller.signal }),
      ]).then(([projects, work]) => {
        if (controller.signal.aborted) return
        setFound({ query, failed: projects.status === 'rejected' || work.status === 'rejected', items: [
          ...(projects.status === 'fulfilled' ? projects.value.items.map(item => ({ id: 'project-' + item.id, group: 'Projects' as const, label: item.name, icon: 'projects', run: () => void navigate('/projects/' + item.id) })) : []),
          ...(work.status === 'fulfilled' ? work.value.items.slice(0, 8).map(({ task, projectName }) => ({ id: 'task-' + task.id, group: 'Tasks' as const, label: task.title, hint: projectName, icon: 'tasks', run: () => void navigate('/tasks/' + task.id) })) : []),
        ] })
      })
    }, 180)
    return () => { window.clearTimeout(timer); controller.abort() }
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [client, query])
  const searching = query.length >= 2 && found.query !== query
  const matches = [...(query.length >= 2 && found.query === query ? found.items : []), ...fixed.filter(item => !query || item.label.toLowerCase().includes(query.toLowerCase()))]
  // Keyboard order follows what is drawn.
  const commands = groups.flatMap(group => matches.filter(item => item.group === group))
  const index = Math.min(active, commands.length - 1), current = commands[index]
  const choose = (command: Command) => { onClose(); command.run() }
  function keys(event: KeyboardEvent) {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault()
      if (!commands.length) return
      const next = (index + (event.key === 'ArrowDown' ? 1 : -1) + commands.length) % commands.length
      setActive(next)
      const option = document.getElementById('command-' + commands[next].id)
      if (option && typeof option.scrollIntoView === 'function') option.scrollIntoView({ block: 'nearest' })
    } else if (event.key === 'Enter' && current && !event.nativeEvent.isComposing) { event.preventDefault(); choose(current) }
  }
  return <Modal labelledBy="command-title" className="command-palette" onClose={onClose}>
    <h2 id="command-title" className="sr-only">Search and commands</h2>
    <div className="command-input"><Icon name="search" /><input data-autofocus role="combobox" aria-expanded="true" aria-controls="command-list" aria-autocomplete="list" aria-activedescendant={current ? 'command-' + current.id : undefined} aria-label="Search tasks, projects and commands" placeholder="Search tasks, projects and commands" maxLength={200} value={text} onChange={event => { setText(event.target.value); setActive(0) }} onKeyDown={keys} /><button type="button" className="icon-button" aria-label="Close search" onClick={onClose}><Icon name="close" size={18} /></button></div>
    <div id="command-list" role="listbox" aria-label="Results">{groups.map(group => {
      const items = commands.filter(item => item.group === group)
      return items.length > 0 && <div key={group} role="group" aria-labelledby={'command-group-' + group.replace(' ', '-')}><p id={'command-group-' + group.replace(' ', '-')} className="command-group">{group}</p>{items.map(item => <div key={item.id} id={'command-' + item.id} role="option" aria-selected={item.id === current?.id} className="command-option" onMouseMove={() => setActive(commands.indexOf(item))} onClick={() => choose(item)}><Icon name={item.icon} size={18} /><span>{item.label}</span>{item.hint && <small>{item.hint}</small>}</div>)}</div>
    })}</div>
    <p className="command-status" role="status">{searching ? 'Searching...' : query.length >= 2 && found.failed ? 'Some results could not be loaded. Check your connection and type again.' : commands.length === 0 ? 'Nothing matches. Try a task title or a project name.' : query.length === 1 ? 'Type one more letter to search tasks and projects.' : ''}</p>
    <p className="command-help" aria-hidden="true"><kbd>↑</kbd><kbd>↓</kbd> move <kbd>Enter</kbd> open <kbd>Esc</kbd> close</p>
  </Modal>
}
