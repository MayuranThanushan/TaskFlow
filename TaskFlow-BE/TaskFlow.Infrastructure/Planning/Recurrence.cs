using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Workspaces;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Notifications;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Projects;
using TaskFlow.Infrastructure.Workspaces;
namespace TaskFlow.Infrastructure.Planning;

public static class Recurrence
{
    public static readonly TimeSpan Lead = TimeSpan.FromDays(1);
    public static DateOnly DateOf(RecurrenceRule r, int n) => r.Frequency switch
    {
        RecurrenceFrequency.Daily => r.AnchorDate.AddDays(n * r.Interval),
        RecurrenceFrequency.Weekly => r.AnchorDate.AddDays(7 * n * r.Interval),
        _ => r.AnchorDate.AddMonths(n * r.Interval) // Always from the anchor, so short months never drift.
    };
    public static DateTime DueUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        for (var i = 0; zone.IsInvalidTime(local) && i < 1440; i++) local = local.AddMinutes(1);
        return zone.IsAmbiguousTime(local) ? DateTime.SpecifyKind(local - zone.GetAmbiguousTimeOffsets(local).Max(), DateTimeKind.Utc) : TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }
    // Move to the first occurrence at or after the cutoff. Occurrences missed while the service
    // was down are skipped instead of flooding the board with overdue copies.
    public static void Advance(RecurrenceRule r, DateTime cutoff)
    {
        var zone = NotificationSchedule.GetZone(r.TimeZone);
        for (; ; r.NextOccurrence++)
        {
            var date = DateOf(r, r.NextOccurrence);
            if (date > r.EndsOn || date.Year > 2300) { r.NextDueUtc = null; return; }
            var due = DueUtc(date, r.LocalTime, zone);
            if (due >= cutoff) { r.NextDueUtc = due; return; }
        }
    }
}
public sealed record RecurrenceResult(int Created, int Paused);
public sealed class RecurrenceGenerator(TaskFlowDbContext db, ProjectScope scope, TimeProvider clock)
{
    private const string Skipped = "skipped";
    public async Task<RecurrenceResult> RunAsync(int limit = 100, CancellationToken token = default)
    {
        var now = clock.GetUtcNow().UtcDateTime; var until = now + Recurrence.Lead; int created = 0, paused = 0;
        var due = await db.RecurrenceRules.AsNoTracking().Where(r => r.NextDueUtc <= until && r.PausedReason == null).OrderBy(r => r.NextDueUtc).ThenBy(r => r.Id).Take(limit).Select(r => new { r.Id, r.WorkspaceId }).ToArrayAsync(token);
        foreach (var item in due)
        {
            token.ThrowIfCancellationRequested(); db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token);
            // The company lock serializes replicas; rule state is re-read after acquiring it.
            await scope.LockAsync(item.WorkspaceId, token);
            var rule = await db.RecurrenceRules.SingleOrDefaultAsync(r => r.Id == item.Id && r.NextDueUtc <= until && r.PausedReason == null, token);
            if (rule is not null)
            {
                var reason = await CreateAsync(rule, now, token);
                if (reason is null) created++; else if (reason != Skipped) { rule.PausedReason = reason; paused++; }
                await db.SaveChangesAsync(token);
            }
            await transaction.CommitAsync(token);
        }
        return new(created, paused);
    }
    // Returns null when a task was created, "skipped" when nothing was due, otherwise the pause reason.
    private async Task<string?> CreateAsync(RecurrenceRule rule, DateTime now, CancellationToken token)
    {
        if (rule.NextDueUtc < now) { Recurrence.Advance(rule, now); if (rule.NextDueUtc is null || rule.NextDueUtc > now + Recurrence.Lead) return Skipped; }
        var context = new WorkspaceReadContext(rule.CreatedByUserId, rule.WorkspaceId); ScopedProject access; TaskItem template;
        // Repeats run with the authority of whoever set the schedule; losing access pauses it.
        try { (access, template) = await scope.TaskAsync(context, rule.TaskId, token); } catch (ProjectAccessException) { return "access_changed"; }
        if (!access.CanWrite) return "access_changed";
        if ((await Platform.PlanCatalogue.ForAsync(db, rule.WorkspaceId, token)).ReadOnly) return "company_read_only";
        try { await PilotQuotas.TaskAsync(db, rule.WorkspaceId, rule.ProjectId, token); } catch (PilotQuotaException) { return "capacity_reached"; }
        var date = Recurrence.DateOf(rule, rule.NextOccurrence);
        if (await db.RecurrenceInstances.AnyAsync(i => i.RuleId == rule.Id && i.OccurrenceDate == date, token)) { rule.NextOccurrence++; Recurrence.Advance(rule, now); return Skipped; }
        var assignee = template.AssigneeId is { } user && await CanWorkAsync(access.Project, user, token) ? template.AssigneeId : null;
        var task = new TaskItem { WorkspaceId = rule.WorkspaceId, ProjectId = rule.ProjectId, Title = template.Title, Description = template.Description, Priority = template.Priority, AssigneeId = assignee,
            DueDateUtc = rule.NextDueUtc, BoardRank = await BoardOrdering.AppendAsync(db, rule.ProjectId, rule.WorkspaceId, TaskState.ToDo, null, token) };
        db.Tasks.Add(task); await db.SaveChangesAsync(token);
        foreach (var label in await db.TaskLabelLinks.AsNoTracking().Where(l => l.WorkspaceId == rule.WorkspaceId && l.TaskId == rule.TaskId).Select(l => l.LabelId).ToArrayAsync(token))
            db.TaskLabelLinks.Add(new() { TaskId = task.Id, LabelId = label, WorkspaceId = rule.WorkspaceId, ProjectId = rule.ProjectId });
        foreach (var text in await db.ChecklistItems.AsNoTracking().Where(i => i.WorkspaceId == rule.WorkspaceId && i.TaskId == rule.TaskId).OrderBy(i => i.Id).Select(i => i.Text).ToArrayAsync(token))
            db.ChecklistItems.Add(new() { TaskId = task.Id, Text = text, WorkspaceId = rule.WorkspaceId, ProjectId = rule.ProjectId });
        db.RecurrenceInstances.Add(new() { RuleId = rule.Id, OccurrenceDate = date, TaskId = task.Id, WorkspaceId = rule.WorkspaceId, ProjectId = rule.ProjectId });
        rule.NextOccurrence++; Recurrence.Advance(rule, now);
        await scope.RecordAsync(context, rule.ProjectId, task.Id, ActivityAction.TaskCreated, token); return null;
    }
    private async Task<bool> CanWorkAsync(Project project, long user, CancellationToken token) =>
        await db.WorkspaceMemberships.AnyAsync(m => m.WorkspaceId == project.WorkspaceId && m.UserId == user && m.State == WorkspaceMembershipState.Active, token)
        && (project.OwnerId == user || await db.ProjectMembers.AnyAsync(m => m.WorkspaceId == project.WorkspaceId && m.ProjectId == project.Id && m.UserId == user && m.RevokedAtUtc == null && m.Role != MembershipRole.Viewer, token));
}
public sealed class RecurrenceWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<RecurrenceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!configuration.GetValue<bool>("Planning:RecurrenceEnabled")) return;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var services = scopes.CreateAsyncScope();
                var result = await services.ServiceProvider.GetRequiredService<RecurrenceGenerator>().RunAsync(token: stop);
                if (result.Created + result.Paused > 0) logger.LogInformation(new EventId(3601, "recurrence.batch"), "Recurring tasks created {Created}; schedules paused {Paused}", result.Created, result.Paused);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(new EventId(3602, "recurrence.failure"), "Recurring task cycle failed ({ExceptionType}); details withheld", error.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
