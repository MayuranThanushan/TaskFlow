# TaskFlow: software requirements specification

| | |
| --- | --- |
| Product | TaskFlow, a multi-company project and task management web app |
| Version | SaaS-047 build, 23 December 2026 |
| Status | Built and tested locally. Pilot hosting on Render and TiDB Cloud. No paying customers. |
| Code | .NET 10 API (`TaskFlow-BE`), React 19 web app (`TaskFlow-FE`), MySQL 8.4 or TiDB |
| Start here | [Run it on Windows](docs/local-setup.md) · [Documentation index](docs/documentation-index.md) · [Fix a failed Render deploy](docs/deployment-repair.md) |

## 1. Introduction

### 1.1 Purpose

This document states what TaskFlow must do and how well it must do it. It is the reference for building, testing and accepting a release. Detailed rules for each feature live in the linked guides, and the guides take precedence on detail.

### 1.2 Scope

TaskFlow lets many separate companies plan and track work in one hosted service. Each company keeps its own people, private projects, tasks, history and settings, and no company can see another's data. The product covers projects, tasks, boards, personal work queues, comments, notifications, planning, files, administration, export and integrations.

Out of scope for this version: payments, single sign-on, user provisioning from identity providers, data residency choices and mobile apps.

### 1.3 Definitions

| Term | Meaning |
| --- | --- |
| Company | A customer organisation, called a *workspace* in the API. Data never crosses between companies. |
| Account | One person's global sign-in. An account can belong to several companies. |
| Company role | Owner, Admin, Member or Guest within one company. |
| Project role | Project owner, Editor or Viewer within one project. A company role never grants access to a private project. |
| Feature flag | A setting that turns a feature on. New features are off in production until switched on. |
| Migration | A versioned database schema change. This build needs 20. |

### 1.4 References

[Architecture](docs/saas-architecture.md) · [Permissions](docs/saas/permissions.md) · [API contract](docs/contracts/README.md) · [Threat model](docs/saas/tenant-threat-model.md) · [Design system](docs/design-system.md) · [Roadmap](Documents/Feature-Release-Roadmap.md) · [Decisions](docs/decisions/README.md)

## 2. Overall description

### 2.1 Users

| User | Needs |
| --- | --- |
| Team member | See what needs doing, update work quickly, talk about a task in one place. |
| Project owner | Plan the work, control who can see a project, follow progress. |
| Company Owner or Admin | Manage people and roles, review history, set policy, export data. |
| Guest | Work on the projects shared with them, and see nothing else. |
| Integrator | Read and change work from another system, and receive change events. |
| Operator | Support a company without reading its private content. |

### 2.2 Operating environment

- Any current desktop or mobile browser, from 320px wide upwards, in light or dark theme.
- API on .NET 10 (Linux container or Windows). Database: MySQL 8.4, or TiDB 8.x for the hosted pilot.
- Pilot hosting: one Render Free web service and a TiDB Cloud Starter database. See [free hosting](docs/free-hosting.md).

### 2.3 Constraints

- Every request is checked against the company and project it names. A resource the user cannot see returns 404. One they can see but may not change returns 403.
- A change, its history record and its outbox event are written in one transaction.
- History never stores private text such as task titles, comments or file names.
- The web app runs under a strict content security policy: no inline scripts and no third-party scripts, fonts or images.
- Schema changes are applied by an operator before deploying. The web process never migrates itself.

### 2.4 Assumptions

- Each company has at least one active Owner.
- Email delivery uses a provider configured privately. Without one, mail is captured locally for testing.
- Hosted file storage and virus scanning are provided before files are switched on in production.

## 3. Functional requirements

Status: **Live** means on in the pilot profile. **Off** means built and tested but switched off in production by default. **Not started** means not yet built.

### 3.1 Accounts and security

| ID | Requirement | Status |
| --- | --- | --- |
| FR-AUTH-01 | People register with an email address, a display name and a password of at least 12 characters that mixes cases, digits and symbols. | Live |
| FR-AUTH-02 | Sign-in uses a secure cookie session that lasts up to 8 hours. Changes are protected against cross-site requests. | Live |
| FR-AUTH-03 | Five failed sign-ins lock the account for 15 minutes, and sign-in attempts are rate limited. | Live |
| FR-AUTH-04 | People can verify their email and recover a lost password with single-use links that expire after one hour. | Off |
| FR-AUTH-05 | People can turn on an authenticator app with recovery codes. A company can require it for its administrators. | Off |
| FR-AUTH-06 | Sensitive actions ask for the current password again. | Live |

Guides: [authentication](docs/authentication.md), [account security](docs/saas/account-security.md), [MFA](docs/saas/mfa.md).

### 3.2 Companies and people

| ID | Requirement | Status |
| --- | --- | --- |
| FR-CO-01 | Anyone signed in can create a company and becomes its Owner. | Live |
| FR-CO-02 | People can switch between the companies they belong to. Each company's pages, filters and drafts stay separate. | Live |
| FR-CO-03 | Owners and Admins can change roles and suspend or remove people, within the role rules. The last active Owner cannot be removed or demoted. | Live |
| FR-CO-04 | Owners and Admins can invite people by email to a company or a project. Invitations expire and can be revoked. | Off |
| FR-CO-05 | An Owner can transfer ownership. Anyone except the last Owner can leave a company. | Live |
| FR-CO-06 | Owners set how long history and deleted content are kept, and can place a legal hold. | Live |

Guides: [lifecycle](docs/saas/workspace-lifecycle.md), [invitations](docs/saas/invitations.md), [policy](docs/saas/pilot-policy.md).

### 3.3 Projects and tasks

| ID | Requirement | Status |
| --- | --- | --- |
| FR-PRJ-01 | Members create private projects. Only the project owner and the people they add can open a project. | Live |
| FR-PRJ-02 | Project owners add company members as Editor or Viewer, change their access, or remove them. | Live |
| FR-TSK-01 | Editors create and edit tasks with a title (up to 200 characters), description, status (To do, In progress, Completed), priority (Low, Medium, High), assignee and due date. | Live |
| FR-TSK-02 | Lists can be searched, filtered, sorted and paged on the server. | Live |
| FR-TSK-03 | Two people editing the same item never overwrite each other silently. The second save is refused and shows what changed. | Live |
| FR-TSK-04 | Deleted projects and tasks disappear at once and are kept for the company's retention period. | Live |
| FR-TSK-05 | Each project has a history of every change: who, what and when. | Live |

Guides: [projects](docs/projects.md), [tasks](docs/tasks.md), [revisions](docs/saas/resource-versions.md), [activity](docs/activity.md).

### 3.4 Board, My work and saved views

| ID | Requirement | Status |
| --- | --- | --- |
| FR-BRD-01 | Each project has a board with one column per status. Columns load and page separately and always show full counts. | Live |
| FR-BRD-02 | Cards move by drag, click or keyboard. Every move is confirmed, and refused moves are undone with an explanation. | Live |
| FR-WRK-01 | My work lists open, due-soon and overdue tasks across every project a person can open, with search. | Live |
| FR-VIEW-01 | People save views for themselves or share them with the company. A shared view only shows what each viewer may see. | Live |

Guides: [board](docs/saas/board-ui.md), [My work](docs/saas/my-work.md), [saved views](docs/saas/saved-views.md).

### 3.5 Collaboration

| ID | Requirement | Status |
| --- | --- | --- |
| FR-COL-01 | People comment on tasks as plain text (up to 5,000 characters) and mention project members. | Off |
| FR-COL-02 | People receive in-app notifications for assignments, mentions and followed tasks, with read state and preferences. | Off |
| FR-COL-03 | People receive due-date reminders and a daily digest, and can set quiet hours. | Off |
| FR-COL-04 | People can follow a task to hear about its changes. | Off |

Guides: [comments](docs/saas/comments.md), [inbox](docs/saas/notification-inbox.md), [reminders](docs/saas/notification-scheduling.md), [watchers](docs/saas/task-watchers.md).

### 3.6 Planning

| ID | Requirement | Status |
| --- | --- | --- |
| FR-PLN-01 | Projects have labels (up to 50) and tasks carry up to 10 of them. | Off |
| FR-PLN-02 | Tasks have checklists of up to 50 items and show progress. | Off |
| FR-PLN-03 | Tasks can be linked as subtask, blocked by or related, within one project. Self-links and loops are refused. | Off |
| FR-PLN-04 | Projects have milestones and a calendar of due dates. | Off |
| FR-PLN-05 | Tasks can repeat daily, weekly or monthly in a chosen timezone, without duplicates. | Off |
| FR-PLN-06 | The board warns when In progress goes over a suggested limit. The warning never blocks a move. | Off |

Guide: [planning](docs/saas/planning.md).

### 3.7 Files

| ID | Requirement | Status |
| --- | --- | --- |
| FR-FIL-01 | People attach images, PDFs, Office, text and CSV files up to 10 MB each and 20 per task. | Off |
| FR-FIL-02 | Contents must match the file type. Files stay unavailable until a virus scan passes. | Off |
| FR-FIL-03 | Downloads check access every time and never open as a page. | Off |

Guide: [attachments](docs/saas/attachments.md).

### 3.8 Plans, export and closure

| ID | Requirement | Status |
| --- | --- | --- |
| FR-PLT-01 | Each company has a plan (Pilot, Team or Business) that sets limits for people, projects, tasks, storage, keys and webhooks. | Off |
| FR-PLT-02 | When a plan lapses after its grace period, the company becomes read-only. People can still remove access and export. | Off |
| FR-PLT-03 | The Owner can download all company data they can open as one JSON file. | Off |
| FR-PLT-04 | The Owner can close the company. It stays read-only for 30 days and can be reopened during that time. | Off |
| FR-PLT-05 | Operators can see counts and states, change a plan and purge a closed company. Every action shows its reason to the company. | Off |
| FR-PLT-06 | Payment collection and invoices. | Not started |

Guide: [plans, export and closure](docs/saas/plans-export-closure.md).

### 3.9 Integrations

| ID | Requirement | Status |
| --- | --- | --- |
| FR-INT-01 | Owners and Admins create API keys (read or read-write, 1 to 365 days). A key never has more access than its creator. | Off |
| FR-INT-02 | Webhooks send signed, identifier-only events to public HTTPS addresses, with retries. | Off |
| FR-INT-03 | Single sign-on (OIDC or SAML) and SCIM provisioning. | Not started |

Guide: [API keys and webhooks](docs/saas/api-keys-and-webhooks.md).

### 3.10 Governance

| ID | Requirement | Status |
| --- | --- | --- |
| FR-AUD-01 | Owners and Admins review and export company governance history, without private names or content. | Live |
| FR-AUD-02 | Security events are recorded separately and are not shown inside companies. | Live |

Guides: [audit](docs/saas/structured-audit.md), [audit console](docs/saas/audit-console.md).

### 3.11 Interface

| ID | Requirement | Status |
| --- | --- | --- |
| FR-UI-01 | One sidebar for company and app pages, and project views in one row of tabs. | Live |
| FR-UI-02 | Light, dark and system themes, remembered per browser. | Live |
| FR-UI-03 | Ctrl+K searches projects, tasks and pages. Quick add creates a task from any company page. | Live |

Guide: [design system](docs/design-system.md).

## 4. Non-functional requirements

| ID | Area | Requirement |
| --- | --- | --- |
| NFR-SEC-01 | Isolation | No request can read or change another company's data. A regression suite of two-company attack cases runs on every build. |
| NFR-SEC-02 | Privacy | Logs, history, health checks and errors never contain passwords, connection strings, tokens or private text. |
| NFR-SEC-03 | Transport | Production requires HTTPS and verified TLS to the database. |
| NFR-SEC-04 | Dependencies | Builds use locked package versions and fail on known high or critical advisories. |
| NFR-ACC-01 | Accessibility | WCAG 2.2 AA. Keyboard-only use works everywhere. Buttons are at least 44px high on phones. |
| NFR-RES-01 | Layout | No sideways scrolling from 320px wide upwards. |
| NFR-PER-01 | Capacity | Lists are paged (at most 100 rows per page). The Pilot plan allows 25 members, 20 projects, 2,000 tasks and 500 tasks per project. |
| NFR-REL-01 | Readiness | `/api/v1/health/ready` returns 200 only when the database is reachable and its schema matches the build exactly. |
| NFR-REL-02 | Delivery | Background work (mail, notifications, webhooks, repeats) retries with limits and never sends the same event twice to one place. |
| NFR-REC-01 | Recovery | Backups can be restored into a new schema with matching counts and history. |
| NFR-OBS-01 | Monitoring | Structured JSON logs, metrics and traces, with no personal data in labels. |

## 5. External interfaces

- **Web app:** served by the API from the same origin.
- **REST API:** `/api/v1` for accounts and `/api/v2/workspaces/{companyId}/...` for company data. 102 paths and 136 operations, described in [openapi.json](docs/contracts/openapi.json). IDs are decimal strings and times are UTC.
- **Webhooks:** POST with a `TaskFlow-Signature` HMAC-SHA256 header.
- **Email:** a provider interface. SendGrid works in staging; local capture is used for testing.
- **Database:** MySQL 8.4 or TiDB 8.x, 20 EF Core migrations.

## 6. Acceptance and verification

A release is accepted when all of these pass on the release commit:

| Check | Last result (local, 20 December 2026) |
| --- | --- |
| Backend tests against MySQL | 507 passed, 0 failed |
| Frontend tests | 250 passed, 0 failed, plus type check, lint and production build |
| Operations and contract checks | 42 passed. API inventory matches the contract. |
| Browser checks against the real API | 23 screens, both themes, no WCAG A or AA findings, no overflow at 320 to 1024px |
| Hosted readiness | 200 after the schema matches the build |
| Migration rehearsal on TiDB | Passed on 23 December 2026, from 16 to 20 migrations |

Evidence: [SaaS-035..047](docs/evidence/saas035-047.json) and earlier files in [docs/evidence](docs/evidence/).

## 7. Open items

| Item | Needed |
| --- | --- |
| Apply migrations 17 to 20 to the hosted TiDB database | Owner's migration connection. See [deployment repair](docs/deployment-repair.md). |
| Payments (SaaS-043) | A billing provider decision |
| SSO, SCIM, residency, independent review (SaaS-048..051) | A customer or auditor requirement |
| Hosted file storage and live virus scanning | A storage choice and a running scanner |
| Several API servers at once, and hosted CI | A paid or shared hosting environment |
| Usability sessions and a review by people who use assistive technology | Real users |
| Update the .NET runtime image from 10.0.11 | The 10.0.11 image is affected by published advisories. Move to the current 10.0 patch before a public launch. |

## 8. Getting started

- Run it on your computer: [local setup](docs/local-setup.md). In short, run `./scripts/Start-Local.ps1 -EnableSaasPreview` from `D:\TaskFlow`.
- Sample data: the [demo company](docs/saas/plans-export-closure.md#demo-company).
- Deploy or repair hosting: [free hosting](docs/free-hosting.md), [deployment repair](docs/deployment-repair.md).
- Everything else: [documentation index](docs/documentation-index.md).
