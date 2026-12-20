using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TaskFlow.Domain.Entities;
namespace TaskFlow.Infrastructure.Persistence.Configurations;

// Company/project/task parents are enforced by composite foreign keys added in the Planning migration.
public sealed class PlanningConfiguration : IEntityTypeConfiguration<TaskLabel>, IEntityTypeConfiguration<TaskLabelLink>,
    IEntityTypeConfiguration<ChecklistItem>, IEntityTypeConfiguration<TaskLink>, IEntityTypeConfiguration<Milestone>,
    IEntityTypeConfiguration<TaskMilestone>, IEntityTypeConfiguration<RecurrenceRule>, IEntityTypeConfiguration<RecurrenceInstance>,
    IEntityTypeConfiguration<ProjectPlanSettings>
{
    // MySql.EntityFrameworkCore writes DateOnly/TimeOnly but materializes DateTime/TimeSpan, so convert explicitly.
    private static readonly ValueConverter<DateOnly, DateTime> Date = new(d => d.ToDateTime(TimeOnly.MinValue), d => DateOnly.FromDateTime(d));
    private static readonly ValueConverter<TimeOnly, TimeSpan> Time = new(t => t.ToTimeSpan(), t => TimeOnly.FromTimeSpan(t));
    private static void Version<T>(EntityTypeBuilder<T> b) where T : class, IVersionedResource =>
        b.Property(x => x.Version).IsConcurrencyToken().HasDefaultValue(1L);
    public void Configure(EntityTypeBuilder<TaskLabel> b)
    {
        b.HasKey(x => x.Id); b.HasAlternateKey(x => new { x.WorkspaceId, x.ProjectId, x.Id }); Version(b);
        b.Property(x => x.Name).HasMaxLength(40); b.Property(x => x.Color).HasMaxLength(12);
        b.HasIndex(x => new { x.ProjectId, x.Name }).IsUnique();
        b.ToTable(t => t.HasCheckConstraint("CK_TaskLabels_Name", "CHAR_LENGTH(TRIM(`Name`)) > 0"));
    }
    public void Configure(EntityTypeBuilder<TaskLabelLink> b)
    {
        b.HasKey(x => new { x.TaskId, x.LabelId });
        b.HasOne<TaskLabel>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.ProjectId, x.LabelId }).HasPrincipalKey(x => new { x.WorkspaceId, x.ProjectId, x.Id });
        b.HasIndex(x => new { x.WorkspaceId, x.ProjectId, x.TaskId });
    }
    public void Configure(EntityTypeBuilder<ChecklistItem> b)
    {
        b.HasKey(x => x.Id); Version(b); b.Property(x => x.Text).HasMaxLength(300);
        b.HasIndex(x => new { x.WorkspaceId, x.ProjectId, x.TaskId, x.Id });
        b.ToTable(t => t.HasCheckConstraint("CK_ChecklistItems_Text", "CHAR_LENGTH(TRIM(`Text`)) > 0"));
    }
    public void Configure(EntityTypeBuilder<TaskLink> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(12);
        b.HasIndex(x => new { x.SourceTaskId, x.TargetTaskId, x.Kind }).IsUnique();
        b.HasIndex(x => new { x.WorkspaceId, x.ProjectId, x.SourceTaskId }); b.HasIndex(x => new { x.WorkspaceId, x.ProjectId, x.TargetTaskId });
        b.ToTable(t => { t.HasCheckConstraint("CK_TaskLinks_Kind", "`Kind` IN ('Subtask','BlockedBy','Related')"); t.HasCheckConstraint("CK_TaskLinks_Self", "`SourceTaskId` <> `TargetTaskId`"); });
    }
    public void Configure(EntityTypeBuilder<Milestone> b)
    {
        b.HasKey(x => x.Id); b.HasAlternateKey(x => new { x.WorkspaceId, x.ProjectId, x.Id }); Version(b);
        b.Property(x => x.Name).HasMaxLength(120); b.Property(x => x.DueDate).HasConversion(Date).HasColumnType("date");
        b.HasIndex(x => new { x.ProjectId, x.DueDate });
        b.ToTable(t => t.HasCheckConstraint("CK_Milestones_Name", "CHAR_LENGTH(TRIM(`Name`)) > 0"));
    }
    public void Configure(EntityTypeBuilder<TaskMilestone> b)
    {
        b.HasKey(x => x.TaskId); b.Property(x => x.TaskId).ValueGeneratedNever();
        b.HasOne<Milestone>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.ProjectId, x.MilestoneId }).HasPrincipalKey(x => new { x.WorkspaceId, x.ProjectId, x.Id });
        b.HasIndex(x => new { x.WorkspaceId, x.ProjectId, x.TaskId });
    }
    public void Configure(EntityTypeBuilder<RecurrenceRule> b)
    {
        b.HasKey(x => x.Id); Version(b); b.HasIndex(x => x.TaskId).IsUnique();
        b.Property(x => x.Frequency).HasConversion<string>().HasMaxLength(12); b.Property(x => x.TimeZone).HasMaxLength(100);
        b.Property(x => x.AnchorDate).HasConversion(Date).HasColumnType("date"); b.Property(x => x.EndsOn).HasConversion(Date).HasColumnType("date"); b.Property(x => x.LocalTime).HasConversion(Time).HasColumnType("time(0)");
        b.Property(x => x.PausedReason).HasMaxLength(40);
        b.HasOne<WorkspaceMembership>().WithMany().HasForeignKey(x => new { x.WorkspaceId, UserId = x.CreatedByUserId });
        b.HasIndex(x => x.NextDueUtc); b.HasIndex(x => new { x.WorkspaceId, x.ProjectId, x.TaskId });
        b.ToTable(t => t.HasCheckConstraint("CK_RecurrenceRules_Interval", "`Interval` BETWEEN 1 AND 52"));
    }
    public void Configure(EntityTypeBuilder<RecurrenceInstance> b)
    {
        b.HasKey(x => new { x.RuleId, x.OccurrenceDate }); b.Property(x => x.OccurrenceDate).HasConversion(Date).HasColumnType("date");
        b.HasOne<RecurrenceRule>().WithMany().HasForeignKey(x => x.RuleId); b.HasIndex(x => new { x.WorkspaceId, x.ProjectId, x.TaskId });
    }
    public void Configure(EntityTypeBuilder<ProjectPlanSettings> b)
    {
        b.HasKey(x => x.ProjectId); b.Property(x => x.ProjectId).ValueGeneratedNever(); Version(b);
        b.HasIndex(x => new { x.WorkspaceId, x.ProjectId });
        b.ToTable(t => t.HasCheckConstraint("CK_ProjectPlanSettings_Wip", "`WipLimit` IS NULL OR `WipLimit` BETWEEN 1 AND 100"));
    }
}
