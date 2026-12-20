using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Features.Platform;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Application.Features.Workspaces;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Workspaces;
namespace TaskFlow.Infrastructure.Platform;

public sealed class Attachments(TaskFlowDbContext db, ProjectScope scope, IFileStore files, IFileScanner scanner, IConfiguration configuration, IHostEnvironment environment, TimeProvider clock) : IAttachments
{
    // Local development has no scanner. Every other environment keeps unscanned files quarantined.
    private bool AllowUnscanned => environment.IsDevelopment() && configuration.GetValue<bool>("Attachments:AllowUnscannedInDevelopment");
    public Task<AttachmentListDto> ListAsync(WorkspaceReadContext c, long taskId, CancellationToken token = default) => scope.ReadAsync(async () => { var (access, task) = await scope.TaskAsync(c, taskId, token); return await Map(c, access, task, token); }, token);
    private async Task<AttachmentListDto> Map(WorkspaceReadContext c, ScopedProject access, TaskItem task, CancellationToken token)
    {
        var rows = await (from a in db.Attachments.AsNoTracking()
                          join u in db.Users.AsNoTracking() on a.UploaderId equals u.Id
                          where a.WorkspaceId == c.WorkspaceId && a.TaskId == task.Id && a.State != AttachmentState.Deleted
                          orderby a.Id
                          select new { a, u.DisplayName }).ToArrayAsync(token);
        return new(rows.Select(r => new AttachmentDto(ProjectScope.Id(r.a.Id), r.a.FileName, r.a.ContentType, r.a.SizeBytes, r.a.State.ToString(), ProjectScope.Id(r.a.UploaderId), r.DisplayName, r.a.CreatedAtUtc,
            access.CanWrite && (r.a.UploaderId == c.ActorId || access.Project.OwnerId == c.ActorId), ProjectScope.Id(r.a.Version))).ToArray(), access.CanWrite);
    }
    public async Task<AttachmentListDto> UploadAsync(WorkspaceReadContext c, long taskId, string fileName, Stream content, CancellationToken token = default)
    {
        ProjectScope.Writable((await scope.TaskAsync(c, taskId, token)).Scope);
        var name = FileRules.Name(fileName); using var buffer = new MemoryStream(); var chunk = new byte[81920]; int read;
        while ((read = await content.ReadAsync(chunk, token)) > 0)
        {
            if (buffer.Length + read > Attachment.MaxBytes) throw new TaskValidationException("file", "Files can be up to 10 MB.");
            buffer.Write(chunk, 0, read);
        }
        if (buffer.Length == 0) throw new TaskValidationException("file", "The file is empty.");
        var type = FileRules.Check(name, buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
        // Scan before taking the company lock; a slow scanner must never block other writers.
        buffer.Position = 0; var scan = await scanner.ScanAsync(buffer, token);
        if (scan == ScanResult.Infected) throw new TaskValidationException("file", "This file was blocked by the malware scanner.");
        var state = scan == ScanResult.Clean || AllowUnscanned ? AttachmentState.Available : AttachmentState.Quarantined;
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)); var hash = Convert.ToHexStringLower(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
        buffer.Position = 0; await files.WriteAsync(key, buffer, token);
        try
        {
            return await scope.WriteAsync(c, async () =>
            {
                var (access, task) = await scope.TaskAsync(c, taskId, token); ProjectScope.Writable(access);
                var own = db.Attachments.Where(a => a.WorkspaceId == c.WorkspaceId && a.PurgedAtUtc == null);
                if (await own.CountAsync(a => a.TaskId == taskId && a.State != AttachmentState.Deleted, token) >= Attachment.PerTask) throw new TaskValidationException("file", $"A task can have up to {Attachment.PerTask} files.");
                var plan = await PlanCatalogue.ForAsync(db, c.WorkspaceId, token);
                if (await own.SumAsync(a => (long?)a.SizeBytes, token) + buffer.Length > plan.Limits.StorageBytes) PilotQuotas.Deny();
                db.Attachments.Add(new() { WorkspaceId = c.WorkspaceId, ProjectId = task.ProjectId, TaskId = taskId, UploaderId = c.ActorId, FileName = name, ContentType = type, SizeBytes = buffer.Length, StorageKey = key, Sha256 = hash, State = state, CreatedAtUtc = clock.GetUtcNow().UtcDateTime });
                await db.SaveChangesAsync(token); await scope.RecordAsync(c, task.ProjectId, taskId, ActivityAction.AttachmentAdded, token);
                return await Map(c, access, task, token);
            }, token);
        }
        catch { files.Delete(key); throw; }
    }
    public async Task<AttachmentContent> OpenAsync(WorkspaceReadContext c, long taskId, long attachmentId, CancellationToken token = default)
    {
        var row = await scope.ReadAsync(async () =>
        {
            await scope.TaskAsync(c, taskId, token);
            return await db.Attachments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == attachmentId && a.WorkspaceId == c.WorkspaceId && a.TaskId == taskId && a.State == AttachmentState.Available, token) ?? throw ProjectScope.Missing();
        }, token);
        try { return new(files.OpenRead(row.StorageKey), row.FileName, row.ContentType); } catch (IOException) { throw ProjectScope.Missing(); }
    }
    public Task DeleteAsync(WorkspaceReadContext c, long taskId, long attachmentId, long expected, CancellationToken token = default) => scope.WriteAsync(c, async () =>
    {
        var (access, task) = await scope.TaskAsync(c, taskId, token); ProjectScope.Writable(access);
        var row = await db.Attachments.SingleOrDefaultAsync(a => a.Id == attachmentId && a.WorkspaceId == c.WorkspaceId && a.TaskId == taskId && a.State != AttachmentState.Deleted, token) ?? throw ProjectScope.Missing();
        if (row.UploaderId != c.ActorId && access.Project.OwnerId != c.ActorId) throw new ProjectAccessException(ProjectAccessDecision.Forbidden);
        ProjectScope.Expect(expected, row.Version);
        row.State = AttachmentState.Deleted; row.DeletedAtUtc = clock.GetUtcNow().UtcDateTime; await db.SaveChangesAsync(token);
        await scope.RecordAsync(c, task.ProjectId, taskId, ActivityAction.AttachmentDeleted, token); return true;
    }, token);
}
public sealed record AttachmentSweep(int Released, int Rejected, int Purged, int Orphans);
// Releases quarantined files once a scanner answers, and removes bytes only after the company's own
// deleted-content period has passed and no legal hold applies.
public sealed class AttachmentSweeper(TaskFlowDbContext db, IFileStore files, IFileScanner scanner, TimeProvider clock)
{
    public async Task<AttachmentSweep> RunAsync(CancellationToken token = default)
    {
        int released = 0, rejected = 0, purged = 0, orphans = 0; var now = clock.GetUtcNow().UtcDateTime;
        foreach (var row in await db.Attachments.Where(a => a.State == AttachmentState.Quarantined).OrderBy(a => a.Id).Take(20).ToArrayAsync(token))
        {
            ScanResult result; try { await using var content = files.OpenRead(row.StorageKey); result = await scanner.ScanAsync(content, token); } catch (IOException) { continue; }
            if (result == ScanResult.Unavailable) break;
            row.State = result == ScanResult.Clean ? AttachmentState.Available : AttachmentState.Rejected; if (result == ScanResult.Clean) released++; else rejected++;
            await db.SaveChangesAsync(token);
        }
        var due = await (from a in db.Attachments join w in db.Workspaces on a.WorkspaceId equals w.Id
                         where a.State == AttachmentState.Deleted && a.PurgedAtUtc == null && !w.LegalHold && a.DeletedAtUtc < now.AddDays(-w.DeletedContentRetentionDays)
                         orderby a.Id select a).Take(100).ToArrayAsync(token);
        foreach (var row in due) { files.Delete(row.StorageKey); row.PurgedAtUtc = now; row.FileName = "purged"; await db.SaveChangesAsync(token); purged++; }
        // A crash between writing bytes and committing metadata leaves an unreferenced file.
        foreach (var page in files.List().Where(f => f.ModifiedUtc < DateTime.UtcNow.AddDays(-1)).Select(f => f.Key).Chunk(200))
        {
            var known = (await db.Attachments.Where(a => page.Contains(a.StorageKey)).Select(a => a.StorageKey).ToArrayAsync(token)).ToHashSet();
            foreach (var key in page.Where(k => !known.Contains(k))) { files.Delete(key); orphans++; }
        }
        return new(released, rejected, purged, orphans);
    }
}
public sealed class AttachmentWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<AttachmentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!configuration.GetValue<bool>("Attachments:Enabled")) return;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var services = scopes.CreateAsyncScope(); var r = await services.ServiceProvider.GetRequiredService<AttachmentSweeper>().RunAsync(stop);
                if (r != new AttachmentSweep(0, 0, 0, 0)) logger.LogInformation(new EventId(3611, "attachments.sweep"), "Attachments released {Released}; rejected {Rejected}; purged {Purged}; orphans removed {Orphans}", r.Released, r.Rejected, r.Purged, r.Orphans);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(new EventId(3612, "attachments.failure"), "Attachment sweep failed ({ExceptionType}); details withheld", error.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromMinutes(5), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
