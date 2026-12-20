# TaskFlow frontend

React and TypeScript application built with Vite. See the [root README](../README.md) and [toolchain guide](../docs/toolchain.md) for workspace setup and pinned versions.

From this directory:

```powershell
npm ci
npm run dev
npm run typecheck
npm test
npm run build
npm run lint
```

The overview displays scoped dashboard totals/status/overdue counts with explicit refresh; see [dashboard](../docs/dashboard.md). Project activity provides date filtering, pagination and retained read-only history; see [activity](../docs/activity.md). The protected profile screen supports display-name editing and immediate navigation updates; see [profile](../docs/profile.md). The application includes responsive registration/sign-in screens, cookie session restoration, protected workspace navigation and logout. Project creation, authorized listing/detail, search/sort/pagination and responsive project pages are implemented; see [projects](../docs/projects.md). Owner-only editing and confirmed soft deletion are implemented. Member listing and owner-managed add-by-ID/confirmed removal are implemented; the overview shows your account ID. Task creation, paginated/searchable listing and direct detail are implemented; see [tasks](../docs/tasks.md). Complete task filter/sort controls preserve URL history; see [task queries](../docs/task-queries.md). Task editing/status changes and confirmed owner-only deletion are implemented; see [task mutations](../docs/task-mutations.md). See [frontend authentication](../docs/frontend-authentication.md) for behavior and verification.

Keep startup code in src/main.tsx, the shell/routes in src/App.tsx, the shared client in src/api and authentication in src/features/auth, project pages/data loading in src/features/projects, task screens/types in src/features/tasks, the live overview in src/features/dashboard, history in src/features/activity, and profile editing in src/features/profile. The development /api proxy and centralized Axios client are configured. Local account flows support HTTP by default; use the [HTTPS setup](../docs/authentication.md#local-https-setup) when testing HTTPS. See [API foundation](../docs/api-foundation.md) for proxy configuration. Do not add secrets to Vite environment variables: client variables are visible in the browser.

Vitest uses jsdom and Testing Library; use `npm run test:watch` for interactive work or `npm run test:ci` for JUnit output. See [testing and CI](../docs/testing.md).

The isolated [browser review suite](../tests/browser/README.md) covers published-app journeys, accessibility, keyboard behavior, security and local demo timings. Its dependencies are separate from this application. See [step 21 evidence](../docs/verification-review.md).

The [workspace UI refresh](../docs/workspace-ui.md) covers the modern sidebar, responsive project/task screens, inline task status, activity center/JSON export, and account/form improvements. See src/workspace.css for shared workspace tokens and responsive rules. Run node tests/browser/workspace.cjs from the repository root for the isolated mocked-API UI review.

SaaS-030 adds a typed read-only board client in src/features/board/board-api.ts and regenerated wire types. It uses captured company clients, cancellation and server access rules. Board UI is not shipped yet; see the [read model](../docs/saas/board-read-model.md) and current release index.

SaaS-031 adds moveBoardTask with captured X-Expected-Version, neighbor revisions, CSRF, cancellation and conflict propagation. It does not fetch fresh revisions or silently replay a move. Rank stays server-owned. The board screen follows in SaaS-032.

SaaS-032 exposes the lazy project board at /companies/:workspaceId/projects/:projectId/board. Project/task-list links open it. Independent pages, full counts, shared click/keyboard/drag confirmation, captured revisions, optimistic rollback and explicit reload/focus recovery are covered by component and real-browser UI tests. See [board guide](../docs/saas/board-ui.md).

<!-- current-documentation-index -->
Current implementation, release boundaries and rollout gates: [documentation index](../docs/documentation-index.md). Release-specific counts and follow-ups above describe their recorded release.

## SaaS-033 update

[My work and authorized search](../docs/saas/my-work.md) adds one company-scoped GET route and a lazy screen with explicit assignment choices, deadline queues, URL filters and deterministic paging. Authorization is checked on every request; descriptions are excluded from summaries. Current contract: 73 paths / 95 operations, seventeen migrations unchanged. Local automated evidence is separate from hosted acceptance.

## SaaS-034 update

[Saved views and persisted defaults](../docs/saas/saved-views.md) adds personal/company visibility, authorized share links, captured revisions and unavailable-default recovery. Apply migration eighteen (SavedViews) before this binary; current API is 76 paths / 102 operations. Development company gates and Vite defaults now match, fixing disabled-gate workspace 404s after restart. Production remains explicitly configured. See the current documentation index for evidence and rollout gates.

## SaaS-035..047 and redesign

Colours live in src/tokens.css and shared components in src/design.css; read the [design system](../docs/design-system.md) before adding a screen. New screens are in src/features/planning, platform and shell, behind the four VITE_PLANNING, ATTACHMENTS, PLATFORM and INTEGRATIONS flags in .env.example.
