import { Icon } from '../../components/Workspace'
import type { Label, TaskPlanSummary } from './types'
export function LabelChip({ label }: { label: Pick<Label, 'name' | 'color'> }) { return <span className={'label-chip label-' + label.color}>{label.name}</span> }
/** Compact planning facts. Every icon has a text equivalent and no fact relies on colour. */
export function PlanBadges({ plan, labels, milestone }: { plan?: TaskPlanSummary; labels: Label[]; milestone?: string }) {
  if (!plan) return null
  const chosen = labels.filter(label => plan.labelIds.includes(label.id))
  const facts = [
    plan.openBlockers > 0 && { icon: 'block', text: 'Blocked by ' + plan.openBlockers, warn: true },
    plan.checklistTotal > 0 && { icon: 'check', text: plan.checklistDone + '/' + plan.checklistTotal, spoken: 'checklist items done' },
    plan.subtasksTotal > 0 && { icon: 'subtask', text: plan.subtasksDone + '/' + plan.subtasksTotal, spoken: 'subtasks done' },
    plan.recurring && { icon: 'repeat', text: 'Repeats' },
    !!milestone && { icon: 'flag', text: milestone },
  ].filter(fact => !!fact) as { icon: string; text: string; spoken?: string; warn?: boolean }[]
  if (!chosen.length && !facts.length) return null
  return <div className="plan-badges">{chosen.map(label => <LabelChip key={label.id} label={label} />)}{facts.map(fact => <span key={fact.icon} className={'plan-fact' + (fact.warn ? ' is-blocked' : '')}><Icon name={fact.icon} size={14} />{fact.text}{fact.spoken && <span className="sr-only"> {fact.spoken}</span>}</span>)}</div>
}
