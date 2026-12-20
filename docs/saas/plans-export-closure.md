# SaaS-042, 044..046: plans, export, closure and operator support

Implemented and verified locally on 20 December 2026. API flag `Platform:Enabled`, browser flag `VITE_PLATFORM_ENABLED`. Off by default in production.

**No payments.** No billing provider is connected (SaaS-043). Plans are capacity tiers without prices, changed by an operator.

| Limit | Pilot | Team | Business |
| --- | ---: | ---: | ---: |
| Members | 25 | 100 | 500 |
| Active projects | 20 | 100 | 400 |
| Active tasks | 2,000 | 10,000 | 50,000 |
| File storage | 250 MB | 5,000 MB | 50,000 MB |
| API keys | 5 | 15 | 50 |
| Webhooks | 3 | 10 | 25 |

Every plan allows 500 active tasks per project. Moving to a smaller plan never deletes anything; it only stops new additions. When a grace period ends the company becomes read-only. People can still be removed, keys revoked, data exported and ownership transferred.

## Export and closure

The Owner confirms with their password. The export is one JSON file with members, projects, tasks, comments, planning data and file checksums. Private projects the Owner cannot open are counted, not included, because company ownership does not grant project access. File contents are downloaded from each task.

Closing a company needs its exact name and the Owner's password, and is refused under legal hold. The company becomes read-only for 30 days and the Owner can cancel at any time. Nothing is erased automatically: after 30 days an operator runs the purge. User accounts and other companies are not affected.

## Operator commands

Run these on the host with the migration database identity, never the runtime one. Each call needs a name and a reason, and the company sees both on its Plan & data page.

```powershell
dotnet TaskFlow.Api.dll --operator=diagnostics --company=12 --by="Support name" --reason="Ticket 431"
dotnet TaskFlow.Api.dll --operator=plan --company=12 --plan=Team --state=Active --by="Support name" --reason="Pilot agreed"
dotnet TaskFlow.Api.dll --operator=plan --company=12 --plan=Team --state=Grace --grace-days=14 --by="Support name" --reason="Renewal late"
# Dry run first. Adding --confirm with the same ID erases the company permanently.
dotnet TaskFlow.Api.dll --operator=purge --company=12 --by="Support name" --reason="Closure ended"
```

Diagnostics show counts and states only, never names, titles or text.

## Demo company

Development only. It creates "Northwind Studio" with six people, three projects and 28 tasks. Choose your own password; it is not stored or printed.

```powershell
$env:TASKFLOW_DEMO_PASSWORD = '<choose one that meets the password rules>'
dotnet run --project TaskFlow-BE/TaskFlow.Api --configuration Release --no-launch-profile -- --operator=demo
Remove-Item Env:TASKFLOW_DEMO_PASSWORD
```

Set `ASPNETCORE_ENVIRONMENT` to `Development` and the database connection first, as in the [README](../../README.md). Then sign in as `maya@example.test`.

[Current documentation index](../documentation-index.md)
