using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Application.Features.Platform;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Application.Features.Workspaces;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Platform;
namespace TaskFlow.Infrastructure.Workspaces;

public sealed partial class WorkspaceLifecycle : IWorkspacePlatform
{
    private async Task<T> ReadAs<T>(WorkspaceReadContext c, Func<WorkspaceRole, Task<T>> read, CancellationToken token)
    {
        await using var snapshot = await reads.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token); await admission.AuthorizeAsync(c, token);
        var role = await reads.WorkspaceMemberships.Where(m => m.WorkspaceId == c.WorkspaceId && m.UserId == c.ActorId).Select(m => m.Role).SingleAsync(token);
        if (role is not (WorkspaceRole.Owner or WorkspaceRole.Admin)) Deny();
        var result = await read(role); await snapshot.CommitAsync(token); return result;
    }
    private static void Administrator(WorkspaceMembership actor) { if (actor.Role is not (WorkspaceRole.Owner or WorkspaceRole.Admin)) Deny(); }
    private static void Owner(WorkspaceMembership actor) { if (actor.Role != WorkspaceRole.Owner) Deny(); }

    public Task<CompanyPlanDto> PlanAsync(WorkspaceReadContext c, CancellationToken token = default) => ReadAs(c, async role =>
    {
        var plan = await PlanCatalogue.ForAsync(reads, c.WorkspaceId, token); var now = clock.GetUtcNow().UtcDateTime;
        var projects = reads.Projects.IgnoreQueryFilters().Where(p => p.WorkspaceId == c.WorkspaceId); var tasks = reads.Tasks.IgnoreQueryFilters().Where(t => t.WorkspaceId == c.WorkspaceId);
        var usage = new PlanUsageDto(await reads.WorkspaceMemberships.CountAsync(m => m.WorkspaceId == c.WorkspaceId && m.State == WorkspaceMembershipState.Active, token),
            await projects.CountAsync(p => p.DeletedAtUtc == null, token), await tasks.CountAsync(t => t.DeletedAtUtc == null && t.Project.DeletedAtUtc == null, token), await projects.CountAsync(token), await tasks.CountAsync(token),
            await reads.Attachments.Where(a => a.WorkspaceId == c.WorkspaceId && a.PurgedAtUtc == null).SumAsync(a => (long?)a.SizeBytes, token) ?? 0,
            await reads.ApiKeys.CountAsync(k => k.WorkspaceId == c.WorkspaceId && k.RevokedAtUtc == null && k.ExpiresAtUtc > now, token), await reads.Webhooks.CountAsync(w => w.WorkspaceId == c.WorkspaceId && w.DeletedAtUtc == null, token));
        var closure = await reads.WorkspaceClosures.AsNoTracking().SingleOrDefaultAsync(x => x.WorkspaceId == c.WorkspaceId, token);
        var actions = await reads.OperatorActions.AsNoTracking().Where(o => o.WorkspaceId == c.WorkspaceId).OrderByDescending(o => o.Id).Take(20).ToArrayAsync(token);
        return new CompanyPlanDto(plan.Key, PlanCatalogue.Version, plan.State.ToString(), plan.GraceEndsAtUtc, plan.ReadOnly, plan.Limits, usage, closure is null ? null : new(closure.RequestedAtUtc, closure.PurgeAfterUtc),
            actions.Select(o => new OperatorActionDto(o.Operator, o.Action, o.Reason, o.CreatedAtUtc)).ToArray(), role == WorkspaceRole.Owner);
    }, token);

    // Private projects the owner cannot open are counted, never exported: company ownership is not implicit project access.
    public async Task<byte[]> ExportAsync(WorkspaceWriteContext c, string password, CancellationToken token = default)
    {
        byte[] result = [];
        await Write(c, async (db, actor) =>
        {
            Owner(actor); await Password(c.ActorId, password, token);
            var all = await db.Projects.AsNoTracking().Where(p => p.WorkspaceId == c.WorkspaceId).OrderBy(p => p.Id).ToArrayAsync(token);
            var granted = (await db.ProjectMembers.AsNoTracking().Where(m => m.WorkspaceId == c.WorkspaceId && m.UserId == c.ActorId && m.RevokedAtUtc == null).Select(m => m.ProjectId).ToArrayAsync(token)).ToHashSet();
            var open = all.Where(p => p.OwnerId == c.ActorId || granted.Contains(p.Id)).ToArray(); var ids = open.Select(p => p.Id).ToArray();
            var tasks = await db.Tasks.AsNoTracking().Where(t => t.WorkspaceId == c.WorkspaceId && ids.Contains(t.ProjectId)).OrderBy(t => t.Id).ToArrayAsync(token);
            var document = new
            {
                format = "taskflow.company-export.v1", exportedAtUtc = clock.GetUtcNow().UtcDateTime, company = new { id = Id(c.WorkspaceId), name = await db.Workspaces.Where(w => w.Id == c.WorkspaceId).Select(w => w.Name).SingleAsync(token) },
                omittedPrivateProjects = all.Length - open.Length,
                members = (await (from m in db.WorkspaceMemberships.AsNoTracking() join u in db.Users.AsNoTracking() on m.UserId equals u.Id where m.WorkspaceId == c.WorkspaceId orderby u.Id select new { u.Id, u.DisplayName, m.Role, m.State, m.JoinedAtUtc }).ToArrayAsync(token))
                    .Select(m => new { id = Id(m.Id), name = m.DisplayName, role = m.Role.ToString(), state = m.State.ToString(), joinedAtUtc = m.JoinedAtUtc }),
                projects = open.Select(p => new { id = Id(p.Id), p.Name, p.Description, ownerId = Id(p.OwnerId), p.CreatedAtUtc, p.UpdatedAtUtc }),
                tasks = tasks.Select(t => new { id = Id(t.Id), projectId = Id(t.ProjectId), t.Title, t.Description, status = t.Status.ToString(), priority = t.Priority.ToString(), assigneeId = t.AssigneeId is { } a ? Id(a) : null, t.DueDateUtc, t.CreatedAtUtc, t.UpdatedAtUtc }),
                comments = (await db.TaskComments.AsNoTracking().Where(x => x.WorkspaceId == c.WorkspaceId && ids.Contains(x.ProjectId) && x.DeletedAtUtc == null).OrderBy(x => x.Id).ToArrayAsync(token)).Select(x => new { id = Id(x.Id), taskId = Id(x.TaskId), authorId = Id(x.AuthorId), x.Body, x.CreatedAtUtc, x.EditedAtUtc }),
                labels = (await db.TaskLabels.AsNoTracking().Where(x => x.WorkspaceId == c.WorkspaceId && ids.Contains(x.ProjectId)).OrderBy(x => x.Id).ToArrayAsync(token)).Select(x => new { id = Id(x.Id), projectId = Id(x.ProjectId), x.Name, x.Color }),
                taskLabels = (await db.TaskLabelLinks.AsNoTracking().Where(x => x.WorkspaceId == c.WorkspaceId && ids.Contains(x.ProjectId)).ToArrayAsync(token)).Select(x => new { taskId = Id(x.TaskId), labelId = Id(x.LabelId) }),
                milestones = (await db.Milestones.AsNoTracking().Where(x => x.WorkspaceId == c.WorkspaceId && ids.Contains(x.ProjectId)).OrderBy(x => x.Id).ToArrayAsync(token)).Select(x => new { id = Id(x.Id), projectId = Id(x.ProjectId), x.Name, x.DueDate, x.CompletedAtUtc }),
                taskMilestones = (await db.TaskMilestones.AsNoTracking().Where(x => x.WorkspaceId == c.WorkspaceId && ids.Contains(x.ProjectId)).ToArrayAsync(token)).Select(x => new { taskId = Id(x.TaskId), milestoneId = Id(x.MilestoneId) }),
                checklists = (await db.ChecklistItems.AsNoTracking().Where(x => x.WorkspaceId == c.WorkspaceId && ids.Contains(x.ProjectId)).OrderBy(x => x.Id).ToArrayAsync(token)).Select(x => new { taskId = Id(x.TaskId), x.Text, x.IsDone }),
                links = (await db.TaskLinks.AsNoTracking().Where(x => x.WorkspaceId == c.WorkspaceId && ids.Contains(x.ProjectId)).OrderBy(x => x.Id).ToArrayAsync(token)).Select(x => new { kind = x.Kind.ToString(), sourceTaskId = Id(x.SourceTaskId), targetTaskId = Id(x.TargetTaskId) }),
                // File bytes are downloaded per file; the hash lets the customer verify each one.
                attachments = (await db.Attachments.AsNoTracking().Where(x => x.WorkspaceId == c.WorkspaceId && ids.Contains(x.ProjectId) && x.State == AttachmentState.Available).OrderBy(x => x.Id).ToArrayAsync(token)).Select(x => new { id = Id(x.Id), taskId = Id(x.TaskId), x.FileName, x.ContentType, x.SizeBytes, x.Sha256 })
            };
            result = JsonSerializer.SerializeToUtf8Bytes(document, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }); Audit(db, c, c.ActorId, "CompanyExported");
        }, token);
        return result;
    }
    public Task RequestClosureAsync(WorkspaceWriteContext c, string companyName, string password, CancellationToken token = default) => Write(c, async (db, actor) =>
    {
        Owner(actor); var company = await db.Workspaces.AsNoTracking().SingleAsync(w => w.Id == c.WorkspaceId, token);
        if (!string.Equals(company.Name, companyName?.Trim(), StringComparison.Ordinal)) throw new TaskValidationException("companyName", "Type the company name exactly to confirm.");
        if (company.LegalHold) throw new TaskValidationException("companyName", "Turn off legal hold in company policy before closing the company.");
        if (await db.WorkspaceClosures.AnyAsync(x => x.WorkspaceId == c.WorkspaceId, token)) Conflict();
        await Password(c.ActorId, password, token); var now = clock.GetUtcNow().UtcDateTime;
        db.WorkspaceClosures.Add(new() { WorkspaceId = c.WorkspaceId, RequestedByUserId = c.ActorId, RequestedAtUtc = now, PurgeAfterUtc = now.AddDays(WorkspaceClosure.GraceDays) }); Audit(db, c, c.ActorId, "CompanyClosureRequested");
    }, token);
    public Task CancelClosureAsync(WorkspaceWriteContext c, string password, CancellationToken token = default) => Write(c, async (db, actor) =>
    {
        Owner(actor); var row = await db.WorkspaceClosures.SingleOrDefaultAsync(x => x.WorkspaceId == c.WorkspaceId, token); if (row is null) Missing();
        await Password(c.ActorId, password, token); db.WorkspaceClosures.Remove(row!); Audit(db, c, c.ActorId, "CompanyClosureCancelled");
    }, token);

    private static ApiKeyDto Map(ApiKey k) => new(Id(k.Id), k.Name, k.Prefix, k.Scope.ToString(), Id(k.CreatedByUserId), k.CreatedAtUtc, k.ExpiresAtUtc, k.LastUsedAtUtc, k.RevokedAtUtc);
    public Task<ApiKeyListDto> ApiKeysAsync(WorkspaceReadContext c, CancellationToken token = default) => ReadAs(c, async _ =>
        new ApiKeyListDto((await reads.ApiKeys.AsNoTracking().Where(k => k.WorkspaceId == c.WorkspaceId).OrderByDescending(k => k.Id).Take(100).ToArrayAsync(token)).Select(Map).ToArray()), token);
    public static string HashKey(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    public async Task<CreatedApiKeyDto> CreateApiKeyAsync(WorkspaceWriteContext c, string name, string scope, int days, string password, CancellationToken token = default)
    {
        // 256 random bits need no slow hash; a database reader still cannot recover the key.
        var secret = "tfk_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)); ApiKey? key = null;
        await Write(c, async (db, actor) =>
        {
            Administrator(actor); name = name?.Trim() ?? ""; if (name.Length is 0 or > 80 || name.Any(char.IsControl)) throw new TaskValidationException("name", "Enter 1 to 80 characters.");
            if (scope is not ("Read" or "Write")) throw new TaskValidationException("scope", "Choose Read or Write."); if (days is < 1 or > 365) throw new TaskValidationException("expiresInDays", "Choose 1 to 365 days.");
            await Password(c.ActorId, password, token); var now = clock.GetUtcNow().UtcDateTime;
            if (await db.ApiKeys.CountAsync(k => k.WorkspaceId == c.WorkspaceId && k.RevokedAtUtc == null && k.ExpiresAtUtc > now, token) >= (await PlanCatalogue.ForAsync(db, c.WorkspaceId, token)).Limits.ApiKeys) PilotQuotas.Deny();
            key = new() { WorkspaceId = c.WorkspaceId, CreatedByUserId = c.ActorId, Name = name, Scope = Enum.Parse<ApiKeyScope>(scope), Prefix = secret[..12], SecretHash = HashKey(secret), CreatedAtUtc = now, ExpiresAtUtc = now.AddDays(days) };
            db.ApiKeys.Add(key); Audit(db, c, c.ActorId, "ApiKeyCreated");
        }, token);
        return new(Map(key!), secret);
    }
    public Task RevokeApiKeyAsync(WorkspaceWriteContext c, long keyId, CancellationToken token = default) => Write(c, async (db, actor) =>
    {
        Administrator(actor); var key = await db.ApiKeys.SingleOrDefaultAsync(k => k.WorkspaceId == c.WorkspaceId && k.Id == keyId, token); if (key is null) Missing(); if (key!.RevokedAtUtc is not null) return;
        key.RevokedAtUtc = clock.GetUtcNow().UtcDateTime; Audit(db, c, key.CreatedByUserId, "ApiKeyRevoked");
    }, token);

    public Task<WebhookListDto> WebhooksAsync(WorkspaceReadContext c, CancellationToken token = default) => ReadAs(c, async _ =>
    {
        var rows = await reads.Webhooks.AsNoTracking().Where(w => w.WorkspaceId == c.WorkspaceId && w.DeletedAtUtc == null).OrderBy(w => w.Id).ToArrayAsync(token); var items = new List<WebhookDto>();
        foreach (var w in rows) items.Add(Map(w, await reads.WebhookDeliveries.AsNoTracking().Where(d => d.WebhookId == w.Id && d.Attempts > 0).OrderByDescending(d => d.Id).FirstOrDefaultAsync(token)));
        return new WebhookListDto(items.ToArray());
    }, token);
    private static WebhookDto Map(Webhook w, WebhookDelivery? last = null) => new(Id(w.Id), w.Url, w.Enabled, w.DisabledReason, w.CreatedAtUtc, Id(w.CreatedByUserId), last?.State.ToString(), last?.StatusCode, last?.CompletedAtUtc);
    public async Task<CreatedWebhookDto> CreateWebhookAsync(WorkspaceWriteContext c, string url, string password, CancellationToken token = default)
    {
        var secret = "whsec_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)); Webhook? hook = null;
        await Write(c, async (db, actor) =>
        {
            Administrator(actor); var address = WebhookPolicy.Url(url?.Trim()); await Password(c.ActorId, password, token);
            if (await db.Webhooks.CountAsync(w => w.WorkspaceId == c.WorkspaceId && w.DeletedAtUtc == null, token) >= (await PlanCatalogue.ForAsync(db, c.WorkspaceId, token)).Limits.Webhooks) PilotQuotas.Deny();
            await using var services = scopes.CreateAsyncScope(); var protector = services.ServiceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector(WebhookPolicy.ProtectorPurpose);
            hook = new() { WorkspaceId = c.WorkspaceId, CreatedByUserId = c.ActorId, Url = address.AbsoluteUri, ProtectedSecret = protector.Protect(secret), CreatedAtUtc = clock.GetUtcNow().UtcDateTime };
            db.Webhooks.Add(hook); Audit(db, c, c.ActorId, "WebhookCreated");
        }, token);
        return new(Map(hook!), secret);
    }
    public Task DeleteWebhookAsync(WorkspaceWriteContext c, long webhookId, CancellationToken token = default) => Write(c, async (db, actor) =>
    {
        Administrator(actor); var hook = await db.Webhooks.SingleOrDefaultAsync(w => w.WorkspaceId == c.WorkspaceId && w.Id == webhookId && w.DeletedAtUtc == null, token); if (hook is null) Missing();
        hook!.Enabled = false; hook.DeletedAtUtc = clock.GetUtcNow().UtcDateTime; hook.ProtectedSecret = ""; Audit(db, c, hook.CreatedByUserId, "WebhookDeleted");
    }, token);
}
