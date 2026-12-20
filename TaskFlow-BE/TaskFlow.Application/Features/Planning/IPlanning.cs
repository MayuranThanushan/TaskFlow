using TaskFlow.Application.Features.Workspaces;
namespace TaskFlow.Application.Features.Planning;

public sealed record TaskLabelDto(string Id, string Name, string Color, string Version);
public sealed record MilestoneDto(string Id, string Name, DateOnly DueDate, DateTime? CompletedAtUtc, int TotalTasks, int CompletedTasks, string Version);
public sealed record ProjectPlanDto(TaskLabelDto[] Labels, MilestoneDto[] Milestones, int? WipLimit, string SettingsVersion, bool CanWrite);
// One compact row per task, for decorating list and board cards without per-card requests.
public sealed record TaskPlanSummaryDto(string TaskId, string[] LabelIds, string? MilestoneId, string? ParentTaskId, int ChecklistDone, int ChecklistTotal, int SubtasksDone, int SubtasksTotal, int OpenBlockers, bool Recurring);
public sealed record ProjectPlanTasksDto(TaskPlanSummaryDto[] Items);
public sealed record ChecklistItemDto(string Id, string Text, bool IsDone, string Version);
public sealed record LinkedTaskDto(string LinkId, string TaskId, string Title, string Status);
public sealed record RecurrenceDto(string Frequency, int Interval, string TimeZone, DateOnly AnchorDate, string LocalTime, DateOnly? EndsOn, DateTime? NextDueUtc, string? PausedReason, string Version);
public sealed record TaskPlanDto(string TaskId, TaskLabelDto[] Labels, MilestoneDto? Milestone, ChecklistItemDto[] Checklist, LinkedTaskDto? Parent, LinkedTaskDto[] Subtasks, LinkedTaskDto[] BlockedBy, LinkedTaskDto[] Blocks, LinkedTaskDto[] Related, RecurrenceDto? Recurrence, bool CanWrite);
public sealed record CalendarTaskDto(string Id, string Title, string Status, string Priority, DateTime DueDateUtc);
public sealed record ProjectCalendarDto(CalendarTaskDto[] Tasks, MilestoneDto[] Milestones);
public sealed record RecurrenceChange(string Frequency, int Interval, string TimeZone, DateOnly AnchorDate, TimeOnly LocalTime, DateOnly? EndsOn, long ExpectedVersion);

public interface IPlanning
{
    Task<ProjectPlanDto> ProjectAsync(WorkspaceReadContext context, long projectId, CancellationToken token = default);
    Task<ProjectPlanTasksDto> TasksAsync(WorkspaceReadContext context, long projectId, CancellationToken token = default);
    Task<ProjectCalendarDto> CalendarAsync(WorkspaceReadContext context, long projectId, DateTime fromUtc, DateTime toUtc, CancellationToken token = default);
    Task<TaskPlanDto> TaskAsync(WorkspaceReadContext context, long taskId, CancellationToken token = default);
    Task<ProjectPlanDto> SetWipAsync(WorkspaceReadContext context, long projectId, int? limit, long expected, CancellationToken token = default);
    Task<ProjectPlanDto> SaveLabelAsync(WorkspaceReadContext context, long projectId, long? labelId, string name, string color, long? expected, CancellationToken token = default);
    Task<ProjectPlanDto> DeleteLabelAsync(WorkspaceReadContext context, long projectId, long labelId, long expected, CancellationToken token = default);
    Task<ProjectPlanDto> SaveMilestoneAsync(WorkspaceReadContext context, long projectId, long? milestoneId, string name, DateOnly due, bool completed, long? expected, CancellationToken token = default);
    Task<ProjectPlanDto> DeleteMilestoneAsync(WorkspaceReadContext context, long projectId, long milestoneId, long expected, CancellationToken token = default);
    Task<TaskPlanDto> SetLabelsAsync(WorkspaceReadContext context, long taskId, long[] labels, CancellationToken token = default);
    Task<TaskPlanDto> SetMilestoneAsync(WorkspaceReadContext context, long taskId, long? milestoneId, CancellationToken token = default);
    Task<TaskPlanDto> SaveChecklistAsync(WorkspaceReadContext context, long taskId, long? itemId, string text, bool done, long? expected, CancellationToken token = default);
    Task<TaskPlanDto> DeleteChecklistAsync(WorkspaceReadContext context, long taskId, long itemId, long expected, CancellationToken token = default);
    Task<TaskPlanDto> LinkAsync(WorkspaceReadContext context, long taskId, string kind, long targetTaskId, CancellationToken token = default);
    Task<TaskPlanDto> UnlinkAsync(WorkspaceReadContext context, long taskId, long linkId, CancellationToken token = default);
    Task<TaskPlanDto> SetRecurrenceAsync(WorkspaceReadContext context, long taskId, RecurrenceChange change, CancellationToken token = default);
    Task<TaskPlanDto> StopRecurrenceAsync(WorkspaceReadContext context, long taskId, long expected, CancellationToken token = default);
}
