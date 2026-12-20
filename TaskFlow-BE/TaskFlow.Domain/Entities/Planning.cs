namespace TaskFlow.Domain.Entities;

// Planning data lives beside tasks, never inside them: TaskItem keeps one canonical row, status and
// revision, so board moves, the v1 contract and dashboard totals are unaffected by planning edits.
public enum TaskLinkKind { Subtask, BlockedBy, Related }
public enum RecurrenceFrequency { Daily, Weekly, Monthly }

public sealed class TaskLabel : IVersionedResource
{
    public const int PerProject = 50, PerTask = 10;
    public static readonly string[] Colors = ["slate", "blue", "violet", "green", "amber", "red", "teal", "pink"];
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "slate";
    public long Version { get; set; } = 1;
}
public sealed class TaskLabelLink
{
    public long TaskId { get; set; }
    public long LabelId { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
}
public sealed class ChecklistItem : IVersionedResource
{
    public const int PerTask = 50;
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
    public long TaskId { get; set; }
    public string Text { get; set; } = "";
    public bool IsDone { get; set; }
    public long Version { get; set; } = 1;
}
// Subtask: Source is the parent and Target the child. BlockedBy: Source waits for Target.
// Related is symmetric and stored once with the smaller ID as Source.
public sealed class TaskLink
{
    public const int PerTask = 50;
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
    public long SourceTaskId { get; set; }
    public long TargetTaskId { get; set; }
    public TaskLinkKind Kind { get; set; }
}
public sealed class Milestone : IVersionedResource
{
    public const int PerProject = 50;
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
    public string Name { get; set; } = "";
    public DateOnly DueDate { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public long Version { get; set; } = 1;
}
public sealed class TaskMilestone
{
    public long TaskId { get; set; }
    public long MilestoneId { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
}
// Occurrence n is derived from the anchor, so month-end rules clamp without drifting
// (31 Jan, 28 Feb, 31 Mar) and daylight-saving changes keep the same wall-clock time.
public sealed class RecurrenceRule : IVersionedResource
{
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
    public long TaskId { get; set; }
    public long CreatedByUserId { get; set; }
    public RecurrenceFrequency Frequency { get; set; }
    public int Interval { get; set; } = 1;
    public string TimeZone { get; set; } = "UTC";
    public DateOnly AnchorDate { get; set; }
    public TimeOnly LocalTime { get; set; }
    public DateOnly? EndsOn { get; set; }
    public int NextOccurrence { get; set; } = 1;
    public DateTime? NextDueUtc { get; set; }
    public string? PausedReason { get; set; }
    public long Version { get; set; } = 1;
}
// Stable deduplication key: one task per rule and local occurrence date, across restarts and replicas.
public sealed class RecurrenceInstance
{
    public long RuleId { get; set; }
    public DateOnly OccurrenceDate { get; set; }
    public long TaskId { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
}
public sealed class ProjectPlanSettings : IVersionedResource
{
    public long ProjectId { get; set; }
    public long WorkspaceId { get; set; }
    public int? WipLimit { get; set; }
    public long Version { get; set; } = 1;
}
