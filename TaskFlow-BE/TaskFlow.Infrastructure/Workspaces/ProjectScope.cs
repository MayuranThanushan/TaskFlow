using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Workspaces;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Persistence;
namespace TaskFlow.Infrastructure.Workspaces;

public sealed record ScopedProject(Project Project, bool CanWrite);

// Shared company -> membership -> project admission for features stored beside projects and tasks.
// Writers take the same company row lock as scoped CRUD, so a revoked member cannot race a write.
public sealed class ProjectScope(TaskFlowDbContext db)
{
    public static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
    public static ProjectAccessException Missing() => new(ProjectAccessDecision.NotFound);
    public async Task<ScopedProject> ProjectAsync(WorkspaceReadContext c, long projectId, CancellationToken token)
    {
        if (c.ActorId <= 0) throw new ProjectAccessException(ProjectAccessDecision.Unauthenticated);
        var role = await db.WorkspaceMemberships.AsNoTracking().Where(m => m.WorkspaceId == c.WorkspaceId && m.UserId == c.ActorId && m.State == WorkspaceMembershipState.Active)
            .Select(m => (WorkspaceRole?)m.Role).SingleOrDefaultAsync(token) ?? throw Missing();
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId && p.WorkspaceId == c.WorkspaceId && p.DeletedAtUtc == null
            && db.WorkspaceMemberships.Any(m => m.WorkspaceId == c.WorkspaceId && m.UserId == p.OwnerId), token) ?? throw Missing();
        if (project.OwnerId == c.ActorId) return new(project, role != WorkspaceRole.Guest);
        var grant = await db.ProjectMembers.AsNoTracking().Where(m => m.WorkspaceId == c.WorkspaceId && m.ProjectId == projectId && m.UserId == c.ActorId && m.RevokedAtUtc == null)
            .Select(m => (MembershipRole?)m.Role).SingleOrDefaultAsync(token) ?? throw Missing();
        return new(project, role != WorkspaceRole.Guest && grant != MembershipRole.Viewer);
    }
    public async Task<(ScopedProject Scope, TaskItem Task)> TaskAsync(WorkspaceReadContext c, long taskId, CancellationToken token)
    {
        var task = await db.Tasks.AsNoTracking().SingleOrDefaultAsync(t => t.Id == taskId && t.WorkspaceId == c.WorkspaceId && t.DeletedAtUtc == null, token) ?? throw Missing();
        return (await ProjectAsync(c, task.ProjectId, token), task);
    }
    public async Task<T> ReadAsync<T>(Func<Task<T>> read, CancellationToken token)
    {
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var result = await read(); await snapshot.CommitAsync(token); return result;
    }
    public async Task<T> WriteAsync<T>(WorkspaceReadContext c, Func<Task<T>> write, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockAsync(c.WorkspaceId, token);
        var result = await write(); await transaction.CommitAsync(token); return result;
    }
    public async Task LockAsync(long workspaceId, CancellationToken token)
    {
        var rows = await db.Workspaces.FromSqlInterpolated($"SELECT * FROM `Workspaces` WHERE `Id` = {workspaceId} FOR UPDATE").AsNoTracking().ToListAsync(token);
        if (rows.Count != 1) throw Missing();
    }
    // Activity, outbox and business rows commit together. Details carry identifiers only, never text.
    public async Task RecordAsync(WorkspaceReadContext c, long projectId, long? taskId, ActivityAction action, CancellationToken token)
    {
        db.ActivityLogs.Add(new() { WorkspaceId = c.WorkspaceId, ProjectId = projectId, TaskId = taskId, ActorUserId = c.ActorId, ActionType = action });
        await Outbox.OutboxEnqueue.CaptureAsync(db, token); await db.SaveChangesAsync(token);
    }
    public static void Writable(ScopedProject scope) { if (!scope.CanWrite) throw new ProjectAccessException(ProjectAccessDecision.Forbidden); }
    public static void Expect(long? expected, long actual) { if (expected != actual) throw new ResourceVersionException(409, "resource.conflict"); }
}
