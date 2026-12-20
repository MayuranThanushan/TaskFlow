import type { ReactNode } from 'react'
import { Icon } from './Workspace'
/** Keeps rarely used filters one step away, and always says how many are active. */
export function MoreFilters({ active, children }: { active: number; children: ReactNode }) {
  return <details className="more-filters"><summary><Icon name="filter" size={17} />Filters{active > 0 && <span className="filter-count">{active}<span className="sr-only"> active</span></span>}</summary><div className="more-filters-body">{children}</div></details>
}
