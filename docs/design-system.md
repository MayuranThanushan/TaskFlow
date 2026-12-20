# TaskFlow design system

20 December 2026. This replaces the visual rules in the earlier [workspace UI refresh](workspace-ui.md); behaviour documented there still applies.

## One place for each decision

| Decision | File |
| --- | --- |
| Every colour, light and dark | [tokens.css](../TaskFlow-FE/src/tokens.css) |
| Shell, shared components, spacing | [design.css](../TaskFlow-FE/src/design.css) |
| Navigation, top bar, theme switch | [AppLayout.tsx](../TaskFlow-FE/src/AppLayout.tsx), [CompanyShell.tsx](../TaskFlow-FE/src/features/shell/CompanyShell.tsx) |
| Command palette, quick add | [shell](../TaskFlow-FE/src/features/shell/) |
| Dialogs, extra filters, rare actions | [Modal](../TaskFlow-FE/src/components/Modal.tsx), [MoreFilters](../TaskFlow-FE/src/components/MoreFilters.tsx), [Person](../TaskFlow-FE/src/components/Person.tsx) |

Never write a colour outside tokens.css. The dark values appear twice there, once for the chosen theme and once for the system preference, and must stay the same. Page styles load on demand after design.css, so shared overrides start with `.workspace-shell`.

## Rules for new screens

1. Add task is the filled button in the top bar. A screen adds at most one more, for the action people came for.
2. Show the two or three filters people use. Put the rest behind **Filters**, which shows how many are active.
3. Put rare or risky actions behind **Manage**, and name who or what they affect.
4. Buttons and fields are at least 44px high on phones and touch screens.
5. Colour never carries meaning alone. Add a word or an icon.
6. Say what happened and offer the next step. Keep people's input after an error, and never repeat a save without asking.
7. Test at 320, 390, 768 and 1440px, in light and dark, with the keyboard only.

## Usability principles applied

| Principle | In TaskFlow |
| --- | --- |
| Jakob's law | Sidebar, top search and Ctrl+K work as in other work tools. |
| Hick's law | Everyday choices stay visible; extra filters and admin forms open on request. |
| Fitts's law | Large targets; Add task stays in the same corner on every company page. |
| Miller's law | Navigation in small groups; project views in one row of tabs. |
| Proximity and common region | Related task details share one panel, and rows share one list. |
| Von Restorff effect | Overdue, blocked and over-limit work stands out from a quiet page. |
| Doherty threshold | Moves show at once and roll back with an explanation if the server refuses. |
| Nielsen: error prevention | Moves are confirmed; closing a company needs its name and a password. |
| Nielsen: recognition over recall | Saved views, recent projects, searchable commands. |

## Measured

A real browser against the real API and a real database, with the production security policy: 21 signed-in screens and both account screens in light and dark. No axe WCAG 2.2 A/AA findings, no contrast failures, no sideways scrolling at 320, 390, 768 or 1024px, and no script errors. Automated checks do not replace a review by people who use assistive technology; that has not been done.

[Documentation index](documentation-index.md)
