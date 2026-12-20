using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Features.Planning;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Application.Features.Workspaces;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Notifications;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Workspaces;
namespace TaskFlow.Infrastructure.Planning;

public sealed class PlanningService(TaskFlowDbContext db, ProjectScope scope, TimeProvider clock) : IPlanning
{
    private static string Id(long id) => ProjectScope.Id(id);
    private static TaskValidationException Invalid(string field, string message) => new(field, message);
    private static string Text(string? value, int max, string field)
    {
        var text = value?.Trim() ?? "";
        return text.Length >= 1 && text.Length <= max && !text.Any(char.IsControl) ? text : throw Invalid(field, $"Enter 1 to {max} characters on one line.");
    }

    public Task<ProjectPlanDto> ProjectAsync(WorkspaceReadContext c, long projectId, CancellationToken token = default) =>
        scope.ReadAsync(async () => await ProjectDto(c, projectId, (await scope.ProjectAsync(c, projectId, token)).CanWrite, token), token);
    private async Task<ProjectPlanDto> ProjectDto(WorkspaceReadContext c, long projectId, bool write, CancellationToken token)
    {
        var labels = await db.TaskLabels.AsNoTracking().Where(l => l.WorkspaceId == c.WorkspaceId && l.ProjectId == projectId).OrderBy(l => l.Name).ToArrayAsync(token);
        var settings = await db.ProjectPlanSettings.AsNoTracking().SingleOrDefaultAsync(s => s.ProjectId == projectId && s.WorkspaceId == c.WorkspaceId, token);
        return new(labels.Select(Map).ToArray(), await Milestones(c, projectId, null, token), settings?.WipLimit, Id(settings?.Version ?? 0), write);
    }
    private static TaskLabelDto Map(TaskLabel l) => new(Id(l.Id), l.Name, l.Color, Id(l.Version));
    private async Task<MilestoneDto[]> Milestones(WorkspaceReadContext c, long projectId, long? only, CancellationToken token)
    {
        var rows = await db.Milestones.AsNoTracking().Where(m => m.WorkspaceId == c.WorkspaceId && m.ProjectId == projectId && (only == null || m.Id == only)).OrderBy(m => m.DueDate).ThenBy(m => m.Id).ToArrayAsync(token);
        var totals = await (from link in db.TaskMilestones.AsNoTracking()
                            join task in db.Tasks.AsNoTracking() on link.TaskId equals task.Id
                            where link.WorkspaceId == c.WorkspaceId && link.ProjectId == projectId
                            group task by link.MilestoneId into g
                            select new { g.Key, Total = g.Count(), Done = g.Count(t => t.Status == TaskState.Done) }).ToDictionaryAsync(x => x.Key, token);
        return rows.Select(m => new MilestoneDto(Id(m.Id), m.Name, m.DueDate, m.CompletedAtUtc, totals.GetValueOrDefault(m.Id)?.Total ?? 0, totals.GetValueOrDefault(m.Id)?.Done ?? 0, Id(m.Version))).ToArray();
    }
    public Task<ProjectPlanTasksDto> TasksAsync(WorkspaceReadContext c, long projectId, CancellationToken token = default) => scope.ReadAsync(async () =>
    {
        await scope.ProjectAsync(c, projectId, token);
        // Project capacity bounds active tasks at 500, so this stays one small grouped read per board.
        var tasks = await db.Tasks.AsNoTracking().Where(t => t.WorkspaceId == c.WorkspaceId && t.ProjectId == projectId).Select(t => new { t.Id, t.Status }).ToDictionaryAsync(t => t.Id, t => t.Status, token);
        var labels = (await db.TaskLabelLinks.AsNoTracking().Where(l => l.WorkspaceId == c.WorkspaceId && l.ProjectId == projectId).ToArrayAsync(token)).ToLookup(l => l.TaskId, l => l.LabelId);
        var milestones = await db.TaskMilestones.AsNoTracking().Where(m => m.WorkspaceId == c.WorkspaceId && m.ProjectId == projectId).ToDictionaryAsync(m => m.TaskId, m => m.MilestoneId, token);
        var checks = await db.ChecklistItems.AsNoTracking().Where(i => i.WorkspaceId == c.WorkspaceId && i.ProjectId == projectId).GroupBy(i => i.TaskId)
            .Select(g => new { g.Key, Total = g.Count(), Done = g.Count(i => i.IsDone) }).ToDictionaryAsync(g => g.Key, token);
        var links = (await db.TaskLinks.AsNoTracking().Where(l => l.WorkspaceId == c.WorkspaceId && l.ProjectId == projectId && l.Kind != TaskLinkKind.Related).ToArrayAsync(token))
            .Where(l => tasks.ContainsKey(l.SourceTaskId) && tasks.ContainsKey(l.TargetTaskId)).ToArray();
        var children = links.Where(l => l.Kind == TaskLinkKind.Subtask).ToLookup(l => l.SourceTaskId, l => tasks[l.TargetTaskId]);
        var parents = links.Where(l => l.Kind == TaskLinkKind.Subtask).ToDictionary(l => l.TargetTaskId, l => l.SourceTaskId);
        var blockers = links.Where(l => l.Kind == TaskLinkKind.BlockedBy && tasks[l.TargetTaskId] != TaskState.Done).ToLookup(l => l.SourceTaskId);
        var recurring = (await db.RecurrenceRules.AsNoTracking().Where(r => r.WorkspaceId == c.WorkspaceId && r.ProjectId == projectId).Select(r => r.TaskId).ToArrayAsync(token)).ToHashSet();
        return new ProjectPlanTasksDto(tasks.Keys.Order().Select(id => new TaskPlanSummaryDto(Id(id), labels[id].Order().Select(Id).ToArray(),
            milestones.TryGetValue(id, out var m) ? Id(m) : null, parents.TryGetValue(id, out var p) ? Id(p) : null,
            checks.GetValueOrDefault(id)?.Done ?? 0, checks.GetValueOrDefault(id)?.Total ?? 0, children[id].Count(s => s == TaskState.Done), children[id].Count(), blockers[id].Count(), recurring.Contains(id))).ToArray());
    }, token);
    public Task<ProjectCalendarDto> CalendarAsync(WorkspaceReadContext c, long projectId, DateTime fromUtc, DateTime toUtc, CancellationToken token = default) => scope.ReadAsync(async () =>
    {
        await scope.ProjectAsync(c, projectId, token);
        if (toUtc <= fromUtc || toUtc - fromUtc > TimeSpan.FromDays(62)) throw Invalid("toUtc", "Choose a range of up to 62 days.");
        var tasks = await db.Tasks.AsNoTracking().Where(t => t.WorkspaceId == c.WorkspaceId && t.ProjectId == projectId && t.DueDateUtc >= fromUtc && t.DueDateUtc < toUtc)
            .OrderBy(t => t.DueDateUtc).ThenBy(t => t.Id).Take(500).ToArrayAsync(token);
        // Milestones are calendar dates, not instants; include a day either side for the viewer's timezone.
        var first = DateOnly.FromDateTime(fromUtc).AddDays(-1); var last = DateOnly.FromDateTime(toUtc).AddDays(1);
        return new ProjectCalendarDto(tasks.Select(t => new CalendarTaskDto(Id(t.Id), t.Title, t.Status.ToString(), t.Priority.ToString(), t.DueDateUtc!.Value)).ToArray(),
            (await Milestones(c, projectId, null, token)).Where(m => m.DueDate >= first && m.DueDate <= last).ToArray());
    }, token);
    public Task<TaskPlanDto> TaskAsync(WorkspaceReadContext c, long taskId, CancellationToken token = default) => scope.ReadAsync(async () =>
    {
        var (access, task) = await scope.TaskAsync(c, taskId, token); return await TaskDto(c, task, access.CanWrite, token);
    }, token);
    private async Task<TaskPlanDto> TaskDto(WorkspaceReadContext c, TaskItem task, bool write, CancellationToken token)
    {
        var labels = await (from link in db.TaskLabelLinks.AsNoTracking()
                            join label in db.TaskLabels.AsNoTracking() on link.LabelId equals label.Id
                            where link.WorkspaceId == c.WorkspaceId && link.TaskId == task.Id
                            orderby label.Name
                            select label).ToArrayAsync(token);
        var milestone = await db.TaskMilestones.AsNoTracking().Where(m => m.WorkspaceId == c.WorkspaceId && m.TaskId == task.Id).Select(m => (long?)m.MilestoneId).SingleOrDefaultAsync(token);
        var checklist = await db.ChecklistItems.AsNoTracking().Where(i => i.WorkspaceId == c.WorkspaceId && i.TaskId == task.Id).OrderBy(i => i.Id).ToArrayAsync(token);
        var links = await db.TaskLinks.AsNoTracking().Where(l => l.WorkspaceId == c.WorkspaceId && l.ProjectId == task.ProjectId && (l.SourceTaskId == task.Id || l.TargetTaskId == task.Id)).OrderBy(l => l.Id).ToArrayAsync(token);
        var ids = links.Select(l => l.SourceTaskId == task.Id ? l.TargetTaskId : l.SourceTaskId).Distinct().ToArray();
        // Deleted tasks disappear here through the task query filter; the link row is retained.
        var others = await db.Tasks.AsNoTracking().Where(t => t.WorkspaceId == c.WorkspaceId && t.ProjectId == task.ProjectId && ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, token);
        LinkedTaskDto[] Pick(Func<TaskLink, bool> match) => links.Where(match).Select(l => (Link: l, Other: others.GetValueOrDefault(l.SourceTaskId == task.Id ? l.TargetTaskId : l.SourceTaskId)))
            .Where(x => x.Other is not null).Select(x => new LinkedTaskDto(Id(x.Link.Id), Id(x.Other!.Id), x.Other.Title, x.Other.Status.ToString())).ToArray();
        var rule = await db.RecurrenceRules.AsNoTracking().SingleOrDefaultAsync(r => r.WorkspaceId == c.WorkspaceId && r.TaskId == task.Id, token);
        return new(Id(task.Id), labels.Select(Map).ToArray(), milestone is { } m ? (await Milestones(c, task.ProjectId, m, token)).SingleOrDefault() : null,
            checklist.Select(i => new ChecklistItemDto(Id(i.Id), i.Text, i.IsDone, Id(i.Version))).ToArray(),
            Pick(l => l.Kind == TaskLinkKind.Subtask && l.TargetTaskId == task.Id).FirstOrDefault(), Pick(l => l.Kind == TaskLinkKind.Subtask && l.SourceTaskId == task.Id),
            Pick(l => l.Kind == TaskLinkKind.BlockedBy && l.SourceTaskId == task.Id), Pick(l => l.Kind == TaskLinkKind.BlockedBy && l.TargetTaskId == task.Id), Pick(l => l.Kind == TaskLinkKind.Related),
            rule is null ? null : new(rule.Frequency.ToString(), rule.Interval, rule.TimeZone, rule.AnchorDate, rule.LocalTime.ToString("HH:mm", CultureInfo.InvariantCulture), rule.EndsOn, rule.NextDueUtc, rule.PausedReason, Id(rule.Version)), write);
    }

    // Admission -> authorization -> change -> activity/outbox, under one company lock. A no-op writes nothing.
    private Task<ProjectPlanDto> ChangeProject(WorkspaceReadContext c, long projectId, Func<Task<bool>> change, CancellationToken token) => scope.WriteAsync(c, async () =>
    {
        ProjectScope.Writable(await scope.ProjectAsync(c, projectId, token));
        if (await change()) { await db.SaveChangesAsync(token); await scope.RecordAsync(c, projectId, null, ActivityAction.ProjectPlanChanged, token); }
        return await ProjectDto(c, projectId, true, token);
    }, token);
    private Task<TaskPlanDto> ChangeTask(WorkspaceReadContext c, long taskId, Func<TaskItem, Task<bool>> change, CancellationToken token) => scope.WriteAsync(c, async () =>
    {
        var (access, task) = await scope.TaskAsync(c, taskId, token); ProjectScope.Writable(access);
        if (await change(task)) { await db.SaveChangesAsync(token); await scope.RecordAsync(c, task.ProjectId, task.Id, ActivityAction.TaskPlanChanged, token); }
        return await TaskDto(c, task, true, token);
    }, token);

    public Task<ProjectPlanDto> SetWipAsync(WorkspaceReadContext c, long projectId, int? limit, long expected, CancellationToken token = default) => ChangeProject(c, projectId, async () =>
    {
        if (limit is < 1 or > 100) throw Invalid("wipLimit", "Choose a limit from 1 to 100, or none.");
        var row = await db.ProjectPlanSettings.SingleOrDefaultAsync(s => s.ProjectId == projectId && s.WorkspaceId == c.WorkspaceId, token);
        ProjectScope.Expect(expected, row?.Version ?? 0);
        if (row?.WipLimit == limit) return false;
        if (row is null) db.ProjectPlanSettings.Add(new() { ProjectId = projectId, WorkspaceId = c.WorkspaceId, WipLimit = limit }); else row.WipLimit = limit;
        return true;
    }, token);
    public Task<ProjectPlanDto> SaveLabelAsync(WorkspaceReadContext c, long projectId, long? labelId, string name, string color, long? expected, CancellationToken token = default) => ChangeProject(c, projectId, async () =>
    {
        name = Text(name, 40, "name"); if (!TaskLabel.Colors.Contains(color)) throw Invalid("color", "Choose a supported label color.");
        var labels = db.TaskLabels.Where(l => l.WorkspaceId == c.WorkspaceId && l.ProjectId == projectId);
        var row = labelId is null ? null : await labels.SingleOrDefaultAsync(l => l.Id == labelId, token) ?? throw ProjectScope.Missing();
        if (row is not null) ProjectScope.Expect(expected, row.Version);
        if (await labels.AnyAsync(l => l.Name == name && l.Id != (labelId ?? 0), token)) throw Invalid("name", "This project already has a label with that name.");
        if (row is null)
        {
            if (await labels.CountAsync(token) >= TaskLabel.PerProject) throw Invalid("name", "This project has reached its label limit.");
            db.TaskLabels.Add(new() { WorkspaceId = c.WorkspaceId, ProjectId = projectId, Name = name, Color = color }); return true;
        }
        if (row.Name == name && row.Color == color) return false;
        row.Name = name; row.Color = color; return true;
    }, token);
    public Task<ProjectPlanDto> DeleteLabelAsync(WorkspaceReadContext c, long projectId, long labelId, long expected, CancellationToken token = default) => ChangeProject(c, projectId, async () =>
    {
        var row = await db.TaskLabels.SingleOrDefaultAsync(l => l.WorkspaceId == c.WorkspaceId && l.ProjectId == projectId && l.Id == labelId, token) ?? throw ProjectScope.Missing();
        ProjectScope.Expect(expected, row.Version);
        db.TaskLabelLinks.RemoveRange(await db.TaskLabelLinks.Where(l => l.WorkspaceId == c.WorkspaceId && l.LabelId == labelId).ToArrayAsync(token)); db.TaskLabels.Remove(row); return true;
    }, token);
    public Task<ProjectPlanDto> SaveMilestoneAsync(WorkspaceReadContext c, long projectId, long? milestoneId, string name, DateOnly due, bool completed, long? expected, CancellationToken token = default) => ChangeProject(c, projectId, async () =>
    {
        name = Text(name, 120, "name"); if (due.Year is < 2000 or > 2200) throw Invalid("dueDate", "Choose a date between 2000 and 2200.");
        var rows = db.Milestones.Where(m => m.WorkspaceId == c.WorkspaceId && m.ProjectId == projectId);
        if (milestoneId is null)
        {
            if (await rows.CountAsync(token) >= Milestone.PerProject) throw Invalid("name", "This project has reached its milestone limit.");
            db.Milestones.Add(new() { WorkspaceId = c.WorkspaceId, ProjectId = projectId, Name = name, DueDate = due, CompletedAtUtc = completed ? clock.GetUtcNow().UtcDateTime : null }); return true;
        }
        var row = await rows.SingleOrDefaultAsync(m => m.Id == milestoneId, token) ?? throw ProjectScope.Missing(); ProjectScope.Expect(expected, row.Version);
        if (row.Name == name && row.DueDate == due && completed == row.CompletedAtUtc.HasValue) return false;
        row.Name = name; row.DueDate = due; row.CompletedAtUtc = completed ? row.CompletedAtUtc ?? clock.GetUtcNow().UtcDateTime : null; return true;
    }, token);
    public Task<ProjectPlanDto> DeleteMilestoneAsync(WorkspaceReadContext c, long projectId, long milestoneId, long expected, CancellationToken token = default) => ChangeProject(c, projectId, async () =>
    {
        var row = await db.Milestones.SingleOrDefaultAsync(m => m.WorkspaceId == c.WorkspaceId && m.ProjectId == projectId && m.Id == milestoneId, token) ?? throw ProjectScope.Missing();
        ProjectScope.Expect(expected, row.Version);
        db.TaskMilestones.RemoveRange(await db.TaskMilestones.Where(m => m.WorkspaceId == c.WorkspaceId && m.MilestoneId == milestoneId).ToArrayAsync(token)); db.Milestones.Remove(row); return true;
    }, token);

    public Task<TaskPlanDto> SetLabelsAsync(WorkspaceReadContext c, long taskId, long[] labels, CancellationToken token = default) => ChangeTask(c, taskId, async task =>
    {
        if (labels.Length > TaskLabel.PerTask || labels.Distinct().Count() != labels.Length) throw Invalid("labelIds", $"Choose up to {TaskLabel.PerTask} different labels.");
        if (await db.TaskLabels.CountAsync(l => l.WorkspaceId == c.WorkspaceId && l.ProjectId == task.ProjectId && labels.Contains(l.Id), token) != labels.Length) throw Invalid("labelIds", "Choose labels from this project.");
        var current = await db.TaskLabelLinks.Where(l => l.WorkspaceId == c.WorkspaceId && l.TaskId == taskId).ToArrayAsync(token);
        var removed = current.Where(l => !labels.Contains(l.LabelId)).ToArray(); var added = labels.Except(current.Select(l => l.LabelId)).ToArray();
        db.TaskLabelLinks.RemoveRange(removed); db.TaskLabelLinks.AddRange(added.Select(id => new TaskLabelLink { TaskId = taskId, LabelId = id, WorkspaceId = c.WorkspaceId, ProjectId = task.ProjectId }));
        return removed.Length + added.Length > 0;
    }, token);
    public Task<TaskPlanDto> SetMilestoneAsync(WorkspaceReadContext c, long taskId, long? milestoneId, CancellationToken token = default) => ChangeTask(c, taskId, async task =>
    {
        if (milestoneId is { } id && !await db.Milestones.AnyAsync(m => m.WorkspaceId == c.WorkspaceId && m.ProjectId == task.ProjectId && m.Id == id, token)) throw Invalid("milestoneId", "Choose a milestone from this project.");
        var row = await db.TaskMilestones.SingleOrDefaultAsync(m => m.WorkspaceId == c.WorkspaceId && m.TaskId == taskId, token);
        if (row?.MilestoneId == milestoneId) return false;
        if (milestoneId is null) db.TaskMilestones.Remove(row!);
        else if (row is null) db.TaskMilestones.Add(new() { TaskId = taskId, MilestoneId = milestoneId.Value, WorkspaceId = c.WorkspaceId, ProjectId = task.ProjectId });
        else row.MilestoneId = milestoneId.Value;
        return true;
    }, token);
    public Task<TaskPlanDto> SaveChecklistAsync(WorkspaceReadContext c, long taskId, long? itemId, string text, bool done, long? expected, CancellationToken token = default) => ChangeTask(c, taskId, async task =>
    {
        text = Text(text, 300, "text"); var items = db.ChecklistItems.Where(i => i.WorkspaceId == c.WorkspaceId && i.TaskId == taskId);
        if (itemId is null)
        {
            if (await items.CountAsync(token) >= ChecklistItem.PerTask) throw Invalid("text", "This checklist has reached its limit.");
            db.ChecklistItems.Add(new() { WorkspaceId = c.WorkspaceId, ProjectId = task.ProjectId, TaskId = taskId, Text = text, IsDone = done }); return true;
        }
        var row = await items.SingleOrDefaultAsync(i => i.Id == itemId, token) ?? throw ProjectScope.Missing(); ProjectScope.Expect(expected, row.Version);
        if (row.Text == text && row.IsDone == done) return false;
        row.Text = text; row.IsDone = done; return true;
    }, token);
    public Task<TaskPlanDto> DeleteChecklistAsync(WorkspaceReadContext c, long taskId, long itemId, long expected, CancellationToken token = default) => ChangeTask(c, taskId, async _ =>
    {
        var row = await db.ChecklistItems.SingleOrDefaultAsync(i => i.WorkspaceId == c.WorkspaceId && i.TaskId == taskId && i.Id == itemId, token) ?? throw ProjectScope.Missing();
        ProjectScope.Expect(expected, row.Version); db.ChecklistItems.Remove(row); return true;
    }, token);
    public Task<TaskPlanDto> LinkAsync(WorkspaceReadContext c, long taskId, string kind, long targetId, CancellationToken token = default) => ChangeTask(c, taskId, async task =>
    {
        if (!Enum.TryParse<TaskLinkKind>(kind, false, out var type) || type.ToString() != kind) throw Invalid("kind", "Choose Subtask, BlockedBy or Related.");
        if (targetId == taskId) throw Invalid("targetTaskId", "A task cannot be linked to itself.");
        // Same message for a missing, foreign or other-project task: no existence probe.
        if (!await db.Tasks.AnyAsync(t => t.Id == targetId && t.WorkspaceId == c.WorkspaceId && t.ProjectId == task.ProjectId, token)) throw Invalid("targetTaskId", "Choose an active task from this project.");
        var (source, target) = type == TaskLinkKind.Related && targetId < taskId ? (targetId, taskId) : (taskId, targetId);
        var links = await db.TaskLinks.AsNoTracking().Where(l => l.WorkspaceId == c.WorkspaceId && l.ProjectId == task.ProjectId && l.Kind == type).ToArrayAsync(token);
        if (links.Any(l => l.SourceTaskId == source && l.TargetTaskId == target)) return false;
        if (new[] { source, target }.Any(end => links.Count(l => l.SourceTaskId == end || l.TargetTaskId == end) >= TaskLink.PerTask)) throw Invalid("targetTaskId", "One of these tasks has reached its link limit.");
        if (type == TaskLinkKind.Subtask && links.Any(l => l.TargetTaskId == target)) throw Invalid("targetTaskId", "That task already belongs to another parent task.");
        if (type != TaskLinkKind.Related && Reaches(links.ToLookup(l => l.SourceTaskId, l => l.TargetTaskId), target, source))
            throw Invalid("targetTaskId", type == TaskLinkKind.Subtask ? "That would make a task its own subtask." : "That would create a circular dependency.");
        db.TaskLinks.Add(new() { WorkspaceId = c.WorkspaceId, ProjectId = task.ProjectId, SourceTaskId = source, TargetTaskId = target, Kind = type }); return true;
    }, token);
    private static bool Reaches(ILookup<long, long> edges, long from, long to)
    {
        var seen = new HashSet<long> { from }; var queue = new Queue<long>(seen);
        while (queue.TryDequeue(out var node)) foreach (var next in edges[node]) { if (next == to) return true; if (seen.Add(next)) queue.Enqueue(next); }
        return false;
    }
    public Task<TaskPlanDto> UnlinkAsync(WorkspaceReadContext c, long taskId, long linkId, CancellationToken token = default) => ChangeTask(c, taskId, async _ =>
    {
        db.TaskLinks.Remove(await db.TaskLinks.SingleOrDefaultAsync(l => l.WorkspaceId == c.WorkspaceId && l.Id == linkId && (l.SourceTaskId == taskId || l.TargetTaskId == taskId), token) ?? throw ProjectScope.Missing()); return true;
    }, token);
    public Task<TaskPlanDto> SetRecurrenceAsync(WorkspaceReadContext c, long taskId, RecurrenceChange r, CancellationToken token = default) => ChangeTask(c, taskId, async task =>
    {
        if (!Enum.TryParse<RecurrenceFrequency>(r.Frequency, false, out var frequency) || frequency.ToString() != r.Frequency) throw Invalid("frequency", "Choose Daily, Weekly or Monthly.");
        if (r.Interval is < 1 or > 52) throw Invalid("interval", "Repeat every 1 to 52 periods.");
        try { NotificationSchedule.GetZone(r.TimeZone); } catch (ArgumentException) { throw Invalid("timeZone", "Choose an IANA timezone, for example Asia/Colombo."); }
        if (r.AnchorDate.Year is < 2000 or > 2200) throw Invalid("anchorDate", "Choose a date between 2000 and 2200.");
        if (r.EndsOn < r.AnchorDate) throw Invalid("endsOn", "The end date cannot be before the first date.");
        if (await db.RecurrenceInstances.AnyAsync(i => i.WorkspaceId == c.WorkspaceId && i.TaskId == taskId, token)) throw Invalid("frequency", "Change the repeat schedule on the original task.");
        var row = await db.RecurrenceRules.SingleOrDefaultAsync(x => x.WorkspaceId == c.WorkspaceId && x.TaskId == taskId, token);
        ProjectScope.Expect(r.ExpectedVersion, row?.Version ?? 0);
        if (row is null) { row = new() { WorkspaceId = c.WorkspaceId, ProjectId = task.ProjectId, TaskId = taskId }; db.RecurrenceRules.Add(row); }
        row.CreatedByUserId = c.ActorId; row.Frequency = frequency; row.Interval = r.Interval; row.TimeZone = r.TimeZone; row.AnchorDate = r.AnchorDate;
        row.LocalTime = r.LocalTime; row.EndsOn = r.EndsOn; row.PausedReason = null; row.NextOccurrence = 1;
        // The task being edited is occurrence zero; begin with the first repeat still ahead of us.
        Recurrence.Advance(row, clock.GetUtcNow().UtcDateTime); return true;
    }, token);
    public Task<TaskPlanDto> StopRecurrenceAsync(WorkspaceReadContext c, long taskId, long expected, CancellationToken token = default) => ChangeTask(c, taskId, async _ =>
    {
        var row = await db.RecurrenceRules.SingleOrDefaultAsync(r => r.WorkspaceId == c.WorkspaceId && r.TaskId == taskId, token) ?? throw ProjectScope.Missing();
        ProjectScope.Expect(expected, row.Version);
        db.RecurrenceInstances.RemoveRange(await db.RecurrenceInstances.Where(i => i.RuleId == row.Id).ToArrayAsync(token)); db.RecurrenceRules.Remove(row); return true;
    }, token);
}
