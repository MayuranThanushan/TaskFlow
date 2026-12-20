export function Icon({ name, size = 20 }: { name: string; size?: number }) {
  const shapes: Record<string, string> = {
    overview: 'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
    projects: 'M3 7V5a2 2 0 0 1 2-2h5l2 3h7a2 2 0 0 1 2 2v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2Z',
    activity: 'M4 12a8 8 0 1 0 2-5 M4 3v5h5 M12 8v5l3 2',
    profile: 'M20 21v-2a6 6 0 0 0-6-6h-4a6 6 0 0 0-6 6v2 M12 3a4 4 0 1 0 0 8 4 4 0 0 0 0-8',
    tasks: 'M9 6h12 M9 12h12 M9 18h12 M3 6l1 1 2-3 M3 12l1 1 2-3 M3 18l1 1 2-3',
    inbox: 'M3 13h5l2 3h4l2-3h5 M5 5h14l2 8v6H3v-6Z', team: 'M16 20v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2 M9 4a3.5 3.5 0 1 0 0 7 3.5 3.5 0 0 0 0-7 M22 20v-2a4 4 0 0 0-3-3.8 M16 4.2a3.5 3.5 0 0 1 0 6.6',
    mail: 'M3 6h18v13H3z M3 7l9 6 9-6', shield: 'M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6Z M9 12l2 2 4-4', policy: 'M6 3h9l4 4v14H6z M14 3v5h5 M9 13h6 M9 17h6',
    plan: 'M4 20V10 M10 20V4 M16 20v-7 M21 20H3', code: 'M8 7l-5 5 5 5 M16 7l5 5-5 5 M13.5 5l-3 14', search: 'M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14 M16 16l5 5',
    menu: 'M4 7h16 M4 12h16 M4 17h16', close: 'M6 6l12 12 M18 6L6 18', switch: 'M8 9l4-4 4 4 M8 15l4 4 4-4', board: 'M4 4h4v16H4z M10 4h4v10h-4z M16 4h4v13h-4z',
    list: 'M4 6h16 M4 12h16 M4 18h16', calendar: 'M4 6h16v15H4z M4 11h16 M8 3v5 M16 3v5', flag: 'M5 21V4 M5 4h12l-2 4 2 4H5', tag: 'M4 4h8l8 8-8 8-8-8z M8.5 8.5h.01', check: 'M5 12l5 5 9-11',
    block: 'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18 M6 6l12 12', repeat: 'M4 12a7 7 0 0 1 12-5l3 3 M19 5v5h-5 M20 12a7 7 0 0 1-12 5l-3-3 M5 19v-5h5', file: 'M6 3h8l4 4v14H6z M14 3v4h4',
    sun: 'M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8 M12 2v2 M12 20v2 M4 12H2 M22 12h-2 M5 5l1.5 1.5 M17.5 17.5L19 19 M5 19l1.5-1.5 M17.5 6.5L19 5', moon: 'M20 14A8 8 0 1 1 10 4a6.5 6.5 0 0 0 10 10Z', device: 'M3 5h18v11H3z M9 20h6 M12 16v4',
    filter: 'M4 6h16 M7 12h10 M10 18h4', bookmark: 'M6 4h12v17l-6-4-6 4z', subtask: 'M6 4v10a3 3 0 0 0 3 3h3 M6 8h6 M14 5h6v6h-6z M14 14h6v6h-6z',
    plus: 'M12 5v14 M5 12h14', arrow: 'M5 12h14 M13 6l6 6-6 6',
  }
  return <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={shapes[name] ?? shapes.tasks} /></svg>
}
export function Badge({ value, children }: { value: string; children?: React.ReactNode }) {
  return <span className={'badge badge-' + value.toLowerCase()}>{children ?? value}</span>
}
