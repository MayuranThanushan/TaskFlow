# TaskFlow

Private projects, membership, tasks, dashboard progress, activity history and profiles. Follow this checklist in order to run the application manually on Windows. Commands use PowerShell and the existing D:\TaskFlow workspace.

## What is new (20 December 2026)

- One sidebar for everything, light and dark themes, search with **Ctrl+K**, and **Add task** on every company page. See the [design system](docs/design-system.md).
- [Labels, checklists, subtasks, blockers, milestones, calendar and repeats](docs/saas/planning.md), [task files](docs/saas/attachments.md), [plans, export and closure](docs/saas/plans-export-closure.md), and [API keys and webhooks](docs/saas/api-keys-and-webhooks.md).
- **Two new migrations** (twenty in total). Back up first, then apply them as in step 5 below.
- The simplest start with everything on: `./scripts/Start-Local.ps1 -EnableSaasPreview`.
- Want sample data? Use the [demo company command](docs/saas/plans-export-closure.md#demo-company).

Payments, single sign-on, cloud file storage, a live virus scanner and public hosting are not connected.

## Local company 404 fix and SaaS-034 update

- [ ] Stop the running API and Vite in their terminals with **Ctrl+C**. Keep the database running.
- [ ] Use a verified backup before applying the new database migration. Configure the database connection privately, as in the setup checklist below.
- [ ] In the API terminal, run:

```powershell
Set-Location D:\TaskFlow
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:WorkspaceReads__Enabled = 'true'
$env:WorkspaceWrites__Enabled = 'true'
$env:WorkspaceLifecycle__Enabled = 'true'
# If using this checkout's local MySQL setup and no connection is already configured:
if ([string]::IsNullOrWhiteSpace($env:ConnectionStrings__TaskFlow)) {
    $env:ConnectionStrings__TaskFlow = (Get-Content .local/mysql/connections.json -Raw | ConvertFrom-Json).development
}
dotnet tool restore
dotnet build TaskFlow.slnx --configuration Release
dotnet ef database update --project TaskFlow-BE/TaskFlow.Infrastructure --startup-project TaskFlow-BE/TaskFlow.Api --configuration Release --no-build
dotnet run --project TaskFlow-BE/TaskFlow.Api --configuration Release --no-build --launch-profile http
```

- [ ] In a second terminal, start the frontend with matching flags:

```powershell
Set-Location D:\TaskFlow\TaskFlow-FE
$env:VITE_WORKSPACES_ENABLED = 'true'
$env:VITE_WORKSPACE_LIFECYCLE_ENABLED = 'true'
$env:VITE_PLANNING_ENABLED = 'true'
$env:VITE_ATTACHMENTS_ENABLED = 'true'
$env:VITE_PLATFORM_ENABLED = 'true'
$env:VITE_INTEGRATIONS_ENABLED = 'true'
npm.cmd ci
npm.cmd run dev -- --host localhost --port 5173 --strictPort
```

- [ ] Open `http://localhost:5173`, sign in, then choose Companies. The Vite proxy defaults to API `http://localhost:5140`. Clear an outdated TASKFLOW_API_TARGET override if it points elsewhere.
- [ ] Expand **Saved views & preferences** in My work, a project list, or a board. Save personal/company views, open share links and set your default. See [saved-view rules](docs/saas/saved-views.md).

The 404 came from a disabled workspace feature gate. Development defaults now enable company mode; explicit old environment flags still override them, so the restart commands above set both sides consistently. Production rollout remains explicit. SaaS-034 adds migration eighteen, **SavedViews**, and brings the API to **76 paths / 102 operations**. Existing historical release counts below remain dated context; use the [documentation index](docs/documentation-index.md) for current status.

## Print the startup checklist or run with visible commands

To print the complete manual commands with this checkout's paths, without starting services, installing dependencies or applying migrations:

```powershell
Set-Location D:\TaskFlow
./scripts/Start-Local.ps1 -PrintCommandsOnly
# Include the company/team/invitation preview flags:
./scripts/Start-Local.ps1 -PrintCommandsOnly -EnableSaasPreview
```

Copy the generated **Terminal A**, **Terminal B** and **Terminal C** sections separately. Each section shows its working directory, settings and commands. The private database connection is loaded by reference; its value is never printed.

To have the helper run the steps while printing the commands and directories:

```powershell
Set-Location D:\TaskFlow
./scripts/Start-Local.ps1 -EnableSaasPreview
```

Normal execution saves the manual checklist at `.local/runtime/startup-commands.ps1` and prints each command before running it. Read that file section by section; do not execute the whole checklist as a single script, because the API and frontend run in separate foreground terminals. Use `-SkipDatabase` with either mode for your own development MySQL, after configuring `ConnectionStrings__TaskFlow` privately in the API terminal. Mail workers are configured separately; this option enables the company/invitation UI and APIs, not email sending. Existing Vite must be restarted to inherit changed preview flags. Keep the checklist below for fully manual startup without the helper.

## 1. Stop the old backend before building

- [ ] In the terminal running the API, press **Ctrl+C**. Also stop Vite with Ctrl+C if you want to restart the frontend. Keep MySQL running.
- [ ] If the backend was started in the background, stop only the API from this checkout with the commands below. Windows locks its loaded DLLs while it is running. Rebuilding first causes MSB3026/MSB3027/MSB3021.

```powershell
Set-Location D:\TaskFlow
$taskflowRoot = (Get-Location).Path
$taskflowApiDll = Join-Path $taskflowRoot 'TaskFlow-BE\TaskFlow.Api\bin\Release\net10.0\TaskFlow.Api.dll'
$taskflowApiExe = Join-Path $taskflowRoot 'TaskFlow-BE\TaskFlow.Api\bin\Release\net10.0\TaskFlow.Api.exe'
Get-CimInstance Win32_Process | Where-Object {
    ($_.Name -eq 'dotnet.exe' -and $_.CommandLine -match ('(?i)(?:^|[\s"])' + [regex]::Escape($taskflowApiDll) + '(?=[\s"]|$)')) -or
    ($_.Name -eq 'TaskFlow.Api.exe' -and $_.ExecutablePath -eq $taskflowApiExe)
} | ForEach-Object {
    Stop-Process -Id $_.ProcessId
    Wait-Process -Id $_.ProcessId -Timeout 15 -ErrorAction SilentlyContinue
}
```

- [ ] Check ports. MySQL uses 13306, API 5140, frontend 5173. If 5140 is still occupied, stop that API in its original terminal before proceeding. Do not terminate every dotnet/node process.

```powershell
Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue |
    Where-Object { $_.LocalPort -in 13306, 5140, 5173 } |
    Select-Object LocalAddress, LocalPort, OwningProcess
```

## 2. Check the required tools

- [ ] Open **Terminal A** in D:\TaskFlow. Check installed tools: .NET SDK 10.0.400 or its allowed compatible patch, Node 22.23.4 and npm 11.3.0. Full version details: [toolchain](docs/toolchain.md).

```powershell
Set-Location D:\TaskFlow
dotnet --version
node --version
npm --version
```

- [ ] Confirm this machine's portable MySQL and private settings exist. All three commands should return True. If they do not, provision a database using [database setup](docs/database-setup.md) before continuing. These ignored files are not included in a fresh checkout.

```powershell
Test-Path .local/mysql/mysql-8.4.11-winx64/bin/mysqld.exe
Test-Path .local/mysql/data
Test-Path .local/mysql/connections.json
```

## 3. Start and verify the database

- [ ] In **Terminal A**, start portable MySQL only if port 13306 is not already listening. This does not initialize, erase or recreate database files.

```powershell
$taskflowMysqlBase = Join-Path (Get-Location) '.local/mysql/mysql-8.4.11-winx64'
$taskflowMysqlData = Join-Path (Get-Location) '.local/mysql/data'
New-Item -ItemType Directory -Force .local/runtime | Out-Null
if (!(Get-NetTCPConnection -State Listen -LocalPort 13306 -ErrorAction SilentlyContinue)) {
    Start-Process -FilePath "$taskflowMysqlBase/bin/mysqld.exe" -ArgumentList @(
        '--no-defaults', "--basedir=$taskflowMysqlBase", "--datadir=$taskflowMysqlData",
        '--port=13306', '--bind-address=127.0.0.1', '--mysqlx=0',
        '--default-time-zone=+00:00', '--character-set-server=utf8mb4',
        '--collation-server=utf8mb4_0900_ai_ci'
    ) -WindowStyle Hidden -RedirectStandardOutput .local/runtime/mysql.stdout.log -RedirectStandardError .local/runtime/mysql.stderr.log
}
```

- [ ] Wait a few seconds, then check MySQL. Expected: mysqld is alive. If it is still starting, repeat the ping. If startup fails, inspect .local/runtime/mysql.stderr.log.

```powershell
$taskflowMysqlAdmin = (Resolve-Path .local/mysql/admin.cnf).Path
& "$taskflowMysqlBase/bin/mysqladmin.exe" "--defaults-extra-file=$taskflowMysqlAdmin" ping
```

## 4. Configure the backend connection

- [ ] In the **same Terminal A**, load the development connection privately. Do not print or commit the connection string. A different terminal does not inherit this setting.

```powershell
$taskflowConnections = Get-Content .local/mysql/connections.json -Raw | ConvertFrom-Json
$env:ConnectionStrings__TaskFlow = $taskflowConnections.development
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Transport__RequireHttps = 'false'
```

For your own MySQL or Docker database, configure ConnectionStrings__TaskFlow for that development database instead. The Compose development port is 3306, while this portable instance uses 13306. Do not target UAT/Production with development migration commands.

## 5. Restore, build and migrate

- [ ] Keep the API stopped. Run each command in **Terminal A** and proceed only after it succeeds.

```powershell
dotnet restore TaskFlow.slnx --locked-mode
dotnet tool restore
dotnet build TaskFlow.slnx --configuration Release --no-restore
dotnet ef database update --project TaskFlow-BE/TaskFlow.Infrastructure --startup-project TaskFlow-BE/TaskFlow.Api --configuration Release --no-build
```

Expected: build succeeds; migration reports applied changes or database already up to date. A missing connection setting or stopped MySQL must be corrected before starting the API.

## 6. Start the backend

- [ ] In **Terminal A**, run the API in the foreground. Leave this terminal open. It uses the build from step 5 and does not rebuild locked files.

```powershell
dotnet run --project TaskFlow-BE/TaskFlow.Api --configuration Release --no-build --launch-profile http
```

Expected: listening on http://localhost:5140. The standalone development API root can return 404; open the frontend URL in step 8.

## 7. Install and start the frontend

- [ ] Open **Terminal B**. Run npm ci on first setup or after package-lock.json changes; stop any existing Vite process before reinstalling dependencies.

```powershell
Set-Location D:\TaskFlow
npm --prefix TaskFlow-FE ci
```

- [ ] Configure the HTTP API proxy and start Vite. Leave Terminal B open.

```powershell
$env:TASKFLOW_API_TARGET = 'http://localhost:5140'
Remove-Item Env:TASKFLOW_HTTPS_PFX -ErrorAction SilentlyContinue
npm --prefix TaskFlow-FE run dev
```

Expected: http://localhost:5173. If port 5173 is occupied, stop the earlier Vite process in its terminal; do not start another copy on a different port accidentally.

## 8. Verify and open the application

- [ ] Open **Terminal C** and check process health, database readiness and the frontend proxy. Every command should print 200.

```powershell
(Invoke-WebRequest http://localhost:5140/api/v1/health/live -UseBasicParsing).StatusCode
(Invoke-WebRequest http://localhost:5140/api/v1/health/ready -UseBasicParsing).StatusCode
(Invoke-WebRequest http://localhost:5173/api/v1/health/ready -UseBasicParsing).StatusCode
(Invoke-WebRequest http://localhost:5173/api/v1/auth/csrf -UseBasicParsing).StatusCode
```

- [ ] Open **http://localhost:5173**. Register an account if needed, then sign in. Registration does not automatically sign in. There are no default passwords or automatically seeded accounts.

## 9. Stop or restart cleanly

- [ ] Stop backend and frontend with **Ctrl+C** in Terminals A and B. Before any new Release build, stop the Release backend first, then repeat steps 4-8. If the backend was launched in the background, use step 1.
- [ ] To stop portable MySQL, run this from the root after stopping the API:

```powershell
$taskflowMysqlBase = Join-Path (Get-Location) '.local/mysql/mysql-8.4.11-winx64'
$taskflowMysqlAdmin = (Resolve-Path .local/mysql/admin.cnf).Path
& "$taskflowMysqlBase/bin/mysqladmin.exe" "--defaults-extra-file=$taskflowMysqlAdmin" shutdown
```

## Troubleshooting checklist

- [ ] **MSB3026/MSB3027/MSB3021 / DLL locked:** stop the API first (step 1), then rebuild. Deleting bin/obj while the API is running does not resolve the underlying lock.
- [ ] **Readiness 503:** confirm MySQL is running, set the connection in the API terminal, apply migrations, then restart the API.
- [ ] **database.configuration_missing:** repeat step 4 in the terminal that actually starts the backend.
- [ ] **401 on auth/me before login:** expected; sign in through the frontend.
- [ ] **404 on API root / missing wwwroot:** development uses Vite at port 5173. A combined release is produced separately.
- [ ] **HTTPS required / certificate problems:** follow [HTTP/HTTPS environment configuration](docs/transport.md). This checklist uses local HTTP; public deployments should use HTTPS.
- [ ] **Need diagnostic files:** application JSON events are under .local/logs/taskflow-*.ndjson. See [logging and troubleshooting](docs/logging-and-startup.md).

## Optional verification checklist

- [ ] Stop the API before building. Start MySQL and set a separate non-root test connection, then run backend tests. This workspace already has a dedicated test connection; never use the development database for tests.

```powershell
$taskflowConnections = Get-Content .local/mysql/connections.json -Raw | ConvertFrom-Json
$env:TASKFLOW_TEST_CONNECTION = $taskflowConnections.test
$env:TASKFLOW_REQUIRE_MYSQL = 'true'
dotnet build TaskFlow.slnx --configuration Release --no-restore
dotnet test TaskFlow.slnx --configuration Release --no-build --no-restore --logger 'trx;LogFileName=backend.trx' --results-directory TestResults/backend
python scripts/verify_test_results.py TestResults/backend/backend.trx
```

- [ ] Run frontend and operations checks from the root:

```powershell
npm --prefix TaskFlow-FE run typecheck
npm --prefix TaskFlow-FE run lint
npm --prefix TaskFlow-FE run test:ci
npm --prefix TaskFlow-FE run build
python -m unittest discover -s tests/operations -v
```

Recorded local results: 122 backend passes with live MySQL and zero skips, 95 frontend passes and 16 operations passes. Without a test connection, 76 live backend tests skip in optional mode; mandatory mode fails. See [testing/CI](docs/testing.md) and the isolated [browser suite](tests/browser/README.md).

## Project and release references

Free public pilot preparation: follow the [Render Free + TiDB checklist](docs/free-hosting.md). Account authorization, Docker execution and public-origin verification remain pending; no public URL is live yet.

[Architecture/ERD](docs/architecture.md), [decisions](docs/decisions/README.md), [API contracts/OpenAPI](docs/contracts/README.md), [demo/acceptance handoff](docs/handoff.md), [delivery backlog](Documents/Delivery-Backlog.md), [deployment](docs/deployment.md), [release runbook](docs/release-runbook.md), [backup/recovery](docs/backup-recovery.md).

The implemented MVP is locally verified. Container execution, hosted CI and selected-host verification remain release gates; nothing has been publicly deployed. Keep private settings, credentials, keys, databases and generated output outside Git.

## Deployment repair

If Render builds successfully but readiness reports `database.schema_mismatch`, follow [the repair checklist](docs/deployment-repair.md). From `D:\TaskFlow`, run `.\scripts\Repair-HostedDatabase.ps1` to check, then `.\scripts\Repair-HostedDatabase.ps1 -Apply` with your private TiDB migration connection before deploying the same commit. The current release requires all seventeen migrations.

## SaaS release status

SaaS-032 adds the [responsive project board](docs/saas/board-ui.md): open a company project and choose Open board, or Board view from its task list. Columns page independently and keep full counts. Drag, keyboard and click/tap share a captured-position confirmation dialog, with optimistic rollback, explicit conflict review and focus recovery. No new migration is added; all seventeen through BoardRank remain required. SaaS-033 now implements My work.

SaaS-031 adds [server-owned rank and atomic move/reorder APIs](docs/saas/board-moves.md). Apply all **seventeen migrations**, including BoardRank, before this binary. Moves require captured task and adjacent-neighbor revisions, preserve atomic audit/outbox history and bound rebalancing to 500 cards. Board reads now default to rank order; the API inventory is 72 paths / 94 operations. SaaS-032 now implements the board screen; next product work is SaaS-034.

SaaS-030 adds the [board read model, full status counts and independently paged columns](docs/saas/board-read-model.md), plus a typed company-scoped client. The API contract now has 71 paths / 93 operations. No new migration is needed; the existing workspace-read gate applies. SaaS-031 implements rank/moves; the board UI remains SaaS-032. See the [documentation index](docs/documentation-index.md) for current implementation and rollout status across all guides.

SaaS-029 adds [delivery reliability, final invitation dispatch authority, private queue-health checks and revocation/load verification](docs/saas/delivery-reliability.md). No additional migration or hosted activation is required. Existing flags remain off; selected-host locking and alert routing remain rollout gates. SaaS-030 implements that read foundation; rank/moves follow in SaaS-031.

SaaS-028 adds [personal task watchers, grouped inbox and quiet/digest controls](docs/saas/task-watchers.md). Its sixteenth migration is included in the current seventeen-migration requirement; apply updated runtime/scheduler grants before deploying. Watcher capture/delivery and the scheduler remain off in the free profile. SaaS-029 adds the linked reliability verification above.

SaaS-027 adds [task comments, safe mentions and revision metadata](docs/saas/comments.md). Apply all fifteen migrations and the matching runtime grants before deploying this revision. Comments and mention delivery remain opt-in; both comment flags are disabled in the free deployment profile. Next: SaaS-028 watchers and notification grouping/noise controls.

SaaS-026 added [due reminders, daily inbox digest and delivery status](docs/saas/notification-scheduling.md). Its separate scheduler remains disabled; no hosted scheduling or reminder email is activated.

SaaS-025 adds the default-off [company inbox, bulk read and recipient preferences](docs/saas/notification-inbox.md). Apply migration thirteen and new runtime grants before deploying this revision. Enable both API and frontend notification flags only in the reviewed preview. SaaS-026 scheduling is described above.

SaaS-024 added the default-off [notification API and transactional materialization](docs/saas/notifications.md), extended by the SaaS-025 inbox UI/preferences above. Its twelfth migration is included in the current seventeen-migration deployment requirement; public-host acceptance remains pending.

SaaS-023 adds the [SendGrid staging setup, shared invitation send budget and onboarding support runbook](docs/saas/onboarding-acceptance.md). Configure your key privately with [Set-SendGridSecrets.ps1](scripts/Set-SendGridSecrets.ps1). Real delivery, bounce callbacks and selected-host acceptance remain explicit gates; public production email remains disabled.

TaskFlow is being developed as multi-company SaaS. The [gap assessment](Documents/Product-Gap-Assessment.md) documents 25 findings; the [feature roadmap](Documents/Feature-Release-Roadmap.md) sequences 51 tasks for workspaces, audit, invitations, notifications, Kanban and later commercial/enterprise capabilities. Read the [architecture proposal](docs/saas-architecture.md) before implementation. Use the [documentation index](docs/documentation-index.md) to distinguish locally implemented features from future work and hosted acceptance gates. SaaS-001 is complete as a design task: [company boundaries and permissions](docs/decisions/0005-commercial-saas-boundaries.md), [migration contract](docs/saas/migration-cutover.md) and [security acceptance cases](docs/saas/tenant-threat-model.md). SaaS-002 adds [delivery/security checks and release gates](docs/ci-release-gates.md); hosted execution and repository protection still need verification. SaaS-003 adds [typed API contracts and drift verification](docs/contracts/README.md). SaaS-004 adds [service metrics and opt-in trace export](docs/observability.md). SaaS-005 selected-host verification awaits hosting; SaaS-006 [shared UI modularization](docs/shared-ui.md) is implemented and verified locally. SaaS-007 adds [repeatable load verification and a draft pilot operating plan](docs/pilot-operations.md), with an 8,000-request local baseline. Pilot sizing approval, named responders and selected-host measurements remain open. SaaS-008 adds [workspace schema expansion and offline legacy backfill](docs/saas/workspace-expansion.md). Tenant context, mandatory scope and v2 cutover remain pending. SaaS-009 adds [default-off workspace-scoped read APIs](docs/saas/workspace-reads.md). SaaS-010 adds [scoped writes and composite references](docs/saas/workspace-writes.md), also disabled by default. SaaS-011 adds [company creation, switching and scoped navigation](docs/saas/company-navigation.md), with the company UI disabled by default. Mandatory scope and coordinated cutover remain pending. SaaS-012 [company/project lifecycle and redacted governance audit](docs/saas/workspace-lifecycle.md) is implemented behind a third default-off flag. SaaS-013 [versioned business audit and restricted security events](docs/saas/structured-audit.md) is implemented and verified locally on 29 October 2026. SaaS-014 [audit console and bounded exports](docs/saas/audit-console.md) is implemented locally on 1 November 2026. SaaS-015 [resource revisions and conflict resolution](docs/saas/resource-versions.md) is implemented locally on 2 November 2026. Apply the sixth migration before running this release. SaaS-016 [atomic pilot quotas and review policies](docs/saas/pilot-policy.md) is implemented locally on 2 November 2026. Apply the seventh migration and review runtime grants before this release. SaaS-017 [transactional outbox and checkpoint worker](docs/saas/outbox-workers.md) is implemented locally on 3 November 2026. Apply the eighth migration and separate producer/worker grants; the worker is opt-in and sends no email. SaaS-018 [email abstraction, templates and private local/staging capture](docs/saas/email-capture.md) is implemented locally on 3 November 2026. Real-provider staging delivery and bounce integration remain gated; production email is disabled. SaaS-019 [account verification, recovery/change and reauthentication](docs/saas/account-security.md) is implemented locally on 4 November 2026. Apply migration nine and API/account-mail grants; email flows remain a default-off local/staging preview. SaaS-020 [company/project invitation API and lifecycle](docs/saas/invitations.md) is implemented locally on 5 November 2026. Apply migration ten and invitation grants; the invitation API remains default off and mail uses local/staging capture. SaaS-021 [invitation onboarding and team-management UI](docs/saas/invitation-ui.md) is implemented locally on 5 November 2026, including verified-recipient preview, signup/login handoff, confirmed resend/revoke and reserved-seat visibility. The UI remains default off. SaaS-022 [MFA, recovery codes and privileged-action policy](docs/saas/mfa.md) is implemented locally on 7 November 2026. Apply migration eleven and API-only MFA grants; enrollment and administrator enforcement remain independently default off. Next is SaaS-023 onboarding delivery, abuse controls and tenant acceptance.

<!-- current-documentation-index -->
Current implementation, release boundaries and rollout gates: [documentation index](docs/documentation-index.md). Release-specific counts and follow-ups above describe their recorded release.

## SaaS-033 ? My work

Open a company and choose **My work**. Search authorized task titles/project names, switch Assigned to me / Unassigned / All visible work, and use due/overdue queues with URL-backed filters. Task, project and board links lead to existing CRUD screens. See [queue, date and access rules](docs/saas/my-work.md). No new migration: seventeen remain required. Current API: 73 paths / 95 operations. Next: SaaS-034 saved views and preferences.
