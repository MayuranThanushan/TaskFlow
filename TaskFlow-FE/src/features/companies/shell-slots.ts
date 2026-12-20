import { createContext, useContext } from 'react'
// Places in the app shell that the open company fills in, so role-aware navigation has one owner.
export type ShellSlots = { switcher: HTMLElement | null; manage: HTMLElement | null; actions: HTMLElement | null; crumb: HTMLElement | null }
export const ShellSlotsContext = createContext<ShellSlots>({ switcher: null, manage: null, actions: null, crumb: null })
export const useShellSlots = () => useContext(ShellSlotsContext)
