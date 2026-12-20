using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Persistence;
namespace TaskFlow.Infrastructure.Platform;

public sealed record OperatorRequest(long Company, string Operator, string Reason);
// Offline operator work only. Every call, including read-only diagnostics, leaves a row the owner can see.
public sealed class CompanyOperations(TaskFlowDbContext db, IFileStore files, TimeProvider clock)
{
    // Children before parents. A test compares this list with every table that has a WorkspaceId column.
    public static readonly string[] PurgeOrder =
    [
        "WebhookDeliveries", "Webhooks", "ApiKeys", "Attachments", "WorkspaceClosures", "WorkspacePlans", "RecurrenceInstances", "RecurrenceRules", "TaskLabelLinks", "TaskMilestones", "ChecklistItems", "TaskLinks",
        "TaskLabels", "Milestones", "ProjectPlanSettings", "ViewPreferences", "SavedViews", "NotificationScheduleCursors", "WatcherNotificationIntents", "TaskWatchers", "UserNotifications", "CommentRevisions", "TaskComments",
        "NotificationPreferences", "InvitationTransitions", "WorkspaceInvitations", "OutboxAttempts", "OutboxDeliveries", "OutboxEvents", "WorkspaceAuditLogs", "ActivityLogs", "Tasks", "ProjectMembers", "Projects", "WorkspaceMemberships"
    ];
    private void Validate(OperatorRequest r)
    {
        if (r.Company <= 0 || r.Operator.Trim().Length is < 2 or > 80 || r.Reason.Trim().Length is < 5 or > 200) throw new ArgumentException("Supply a company ID, operator name and reason.");
    }
    private void Record(OperatorRequest r, string action) => db.OperatorActions.Add(new() { WorkspaceId = r.Company, Operator = r.Operator.Trim(), Action = action, Reason = r.Reason.Trim(), CreatedAtUtc = clock.GetUtcNow().UtcDateTime });

    // Counts and states only: no names, titles, text, addresses or file names.
    public async Task<object> DiagnosticsAsync(OperatorRequest r, CancellationToken token = default)
    {
        Validate(r); if (!await db.Workspaces.AnyAsync(w => w.Id == r.Company, token)) throw new ArgumentException("Unknown company.");
        Record(r, "SupportDiagnostics"); await db.SaveChangesAsync(token); var plan = await PlanCatalogue.ForAsync(db, r.Company, token); var day = clock.GetUtcNow().UtcDateTime.AddDays(-1);
        return new
        {
            code = "operator.diagnostics", companyId = r.Company, plan = plan.Key, planState = plan.State.ToString(), plan.ReadOnly, legalHold = await db.Workspaces.Where(w => w.Id == r.Company).Select(w => w.LegalHold).SingleAsync(token),
            activeMembers = await db.WorkspaceMemberships.CountAsync(m => m.WorkspaceId == r.Company && m.State == WorkspaceMembershipState.Active, token), activeOwners = await db.WorkspaceMemberships.CountAsync(m => m.WorkspaceId == r.Company && m.State == WorkspaceMembershipState.Active && m.Role == WorkspaceRole.Owner, token),
            projects = await db.Projects.CountAsync(p => p.WorkspaceId == r.Company, token), tasks = await db.Tasks.CountAsync(t => t.WorkspaceId == r.Company, token), changesLastDay = await db.OutboxEvents.CountAsync(e => e.WorkspaceId == r.Company && e.CreatedAtUtc > day, token),
            outboxPending = await db.OutboxDeliveries.CountAsync(d => d.WorkspaceId == r.Company && d.State == DeliveryState.Pending, token), outboxDeadLetter = await db.OutboxDeliveries.CountAsync(d => d.WorkspaceId == r.Company && d.State == DeliveryState.DeadLetter, token),
            attachmentsQuarantined = await db.Attachments.CountAsync(a => a.WorkspaceId == r.Company && a.State == AttachmentState.Quarantined, token), storageBytes = await db.Attachments.Where(a => a.WorkspaceId == r.Company && a.PurgedAtUtc == null).SumAsync(a => (long?)a.SizeBytes, token) ?? 0,
            recurrencePaused = await db.RecurrenceRules.CountAsync(x => x.WorkspaceId == r.Company && x.PausedReason != null, token), webhooksDisabled = await db.Webhooks.CountAsync(w => w.WorkspaceId == r.Company && !w.Enabled && w.DeletedAtUtc == null, token),
            webhookFailures = await db.WebhookDeliveries.CountAsync(d => d.WorkspaceId == r.Company && d.State == WebhookDeliveryState.Failed, token)
        };
    }
    public async Task<object> SetPlanAsync(OperatorRequest r, string plan, PlanState state, int graceDays = 14, CancellationToken token = default)
    {
        Validate(r); if (!PlanCatalogue.Plans.ContainsKey(plan) || !Enum.IsDefined(state) || graceDays is < 1 or > 90) throw new ArgumentException("Unknown plan or state.");
        await using var transaction = await Lock(r.Company, token);
        var row = await db.WorkspacePlans.SingleOrDefaultAsync(p => p.WorkspaceId == r.Company, token); if (row is null) { row = new() { WorkspaceId = r.Company }; db.WorkspacePlans.Add(row); }
        row.PlanKey = plan; row.State = state; row.GraceEndsAtUtc = state == PlanState.Grace ? clock.GetUtcNow().UtcDateTime.AddDays(graceDays) : null; row.Version++;
        Record(r, "Plan:" + plan + ":" + state); await db.SaveChangesAsync(token); await transaction.CommitAsync(token);
        // A smaller plan never deletes anything; existing work stays and only new additions are refused.
        return new { code = "operator.plan_changed", companyId = r.Company, plan, state = state.ToString(), row.GraceEndsAtUtc };
    }
    public async Task<object> PurgeAsync(OperatorRequest r, bool confirmed, CancellationToken token = default)
    {
        Validate(r); await using var transaction = await Lock(r.Company, token); var now = clock.GetUtcNow().UtcDateTime;
        var hold = await db.Workspaces.Where(w => w.Id == r.Company).Select(w => w.LegalHold).SingleAsync(token); var closure = await db.WorkspaceClosures.AsNoTracking().SingleOrDefaultAsync(c => c.WorkspaceId == r.Company, token);
        var blocked = hold ? "legal_hold" : closure is null ? "closure_not_requested" : closure.PurgeAfterUtc > now ? "waiting_period" : null; var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in PurgeOrder) counts[table] = await Scalar($"SELECT COUNT(*) FROM `{table}` WHERE `WorkspaceId` = {r.Company}", token);
        if (blocked is not null || !confirmed)
        {
            Record(r, "PurgeDryRun"); await db.SaveChangesAsync(token); await transaction.CommitAsync(token);
            return new { code = "operator.purge_dry_run", companyId = r.Company, blocked, purgeAfterUtc = closure?.PurgeAfterUtc, rows = counts };
        }
        var keys = await db.Attachments.Where(a => a.WorkspaceId == r.Company && a.PurgedAtUtc == null).Select(a => a.StorageKey).ToArrayAsync(token);
        // Table names come only from the constant list above; the ID is a parsed number.
        foreach (var table in PurgeOrder) await Scalar($"DELETE FROM `{table}` WHERE `WorkspaceId` = {r.Company}; SELECT ROW_COUNT()", token);
        await Scalar($"DELETE FROM `Workspaces` WHERE `Id` = {r.Company}; SELECT ROW_COUNT()", token);
        Record(r, "PurgeCompleted"); await db.SaveChangesAsync(token); await transaction.CommitAsync(token);
        // Files go after the commit; anything missed becomes an orphan and the attachment sweep removes it.
        var failed = 0; foreach (var key in keys) try { files.Delete(key); } catch (IOException) { failed++; }
        return new { code = "operator.purge_completed", companyId = r.Company, rows = counts, filesRemoved = keys.Length - failed, filesLeftForSweep = failed };
    }
    private async Task<IDbContextTransaction> Lock(long company, CancellationToken token)
    {
        var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        if ((await db.Workspaces.FromSqlInterpolated($"SELECT * FROM `Workspaces` WHERE `Id` = {company} FOR UPDATE").AsNoTracking().ToListAsync(token)).Count == 1) return transaction;
        await transaction.DisposeAsync(); throw new ArgumentException("Unknown company.");
    }
    private async Task<long> Scalar(string sql, CancellationToken token)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand(); command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction(); command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture);
    }
}
