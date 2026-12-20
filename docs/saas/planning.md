# SaaS-035..038: board guidance, labels, checklists, links, milestones, calendar and repeats

Implemented and verified locally on 20 December 2026. API flag `Planning:Enabled`, repeat worker flag `Planning:RecurrenceEnabled`, browser flag `VITE_PLANNING_ENABLED`. All three are off in production defaults and on in the Development settings or the preview script.

## What people can do

| Feature | Where | Rules |
| --- | --- | --- |
| Work in progress hint | Board, Labels & milestones tab | A suggested maximum for In progress. It warns and never blocks a move. |
| Labels | Task page, cards, Labels & milestones tab | Up to 50 per project and 10 per task, with a name and one of eight named colours. Colour is never the only signal. |
| Checklist | Task page, cards | Up to 50 items. Progress shows as done/total and does not change dashboard task totals. |
| Subtasks, blocked by, related | Task page, cards | Up to 50 per task, same project only. A task cannot link to itself, and subtask and blocking chains cannot form a loop. Blocked tasks explain why and can still be worked on. |
| Milestones | Labels & milestones tab, cards, calendar | A calendar date, not an instant, so it stays the same day in every timezone. |
| Calendar | Calendar tab | Tasks by due date and milestones. On phones it becomes a day list. |
| Repeat | Task page | Daily, weekly or monthly, at a local time in a named timezone. |

## How repeats behave

- Monthly repeats always count from the first date, so 31 January does not drift after February.
- Occurrences missed while the service was down are skipped instead of filling the board with overdue copies.
- Each occurrence has a unique key, so a restart or a second server cannot create it twice.
- A repeat runs with the authority of the person who set it. If they lose access, or the company reaches its task limit, it pauses and says why.

## Access and consistency

Everyone who can open the project can read planning data. Owners and Editors can change it; Viewers and Guests cannot. Links to a missing, deleted or foreign task all give the same answer, so nobody can probe for hidden work. Every change is written together with its history and outbox event. Text such as label names and checklist items never enters the audit history.

Apply migration **20261220090729_Planning** (the nineteenth) and the planning grants in the [role example](../../deploy/database-roles.sql.example) first.

[Current documentation index](../documentation-index.md)
