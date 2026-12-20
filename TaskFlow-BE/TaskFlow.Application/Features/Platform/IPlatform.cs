using TaskFlow.Application.Features.Workspaces;
namespace TaskFlow.Application.Features.Platform;

// 409 company.read_only: the plan lapsed or the company is closing. Reads, export and safety actions still work.
public sealed class CompanyReadOnlyException : Exception { }

public sealed record AttachmentDto(string Id, string FileName, string ContentType, long SizeBytes, string State, string UploaderId, string UploaderName, DateTime CreatedAtUtc, bool CanDelete, string Version);
public sealed record AttachmentListDto(AttachmentDto[] Items, bool CanUpload);
public sealed record AttachmentContent(Stream Content, string FileName, string ContentType);
public interface IAttachments
{
    Task<AttachmentListDto> ListAsync(WorkspaceReadContext context, long taskId, CancellationToken token = default);
    Task<AttachmentListDto> UploadAsync(WorkspaceReadContext context, long taskId, string fileName, Stream content, CancellationToken token = default);
    Task<AttachmentContent> OpenAsync(WorkspaceReadContext context, long taskId, long attachmentId, CancellationToken token = default);
    Task DeleteAsync(WorkspaceReadContext context, long taskId, long attachmentId, long expectedVersion, CancellationToken token = default);
}

public sealed record PlanLimitsDto(int Members, int Projects, int Tasks, int ProjectTasks, int RetainedProjects, int RetainedTasks, long StorageBytes, int ApiKeys, int Webhooks);
public sealed record PlanUsageDto(int Members, int Projects, int Tasks, int RetainedProjects, int RetainedTasks, long StorageBytes, int ApiKeys, int Webhooks);
public sealed record OperatorActionDto(string Operator, string Action, string Reason, DateTime CreatedAtUtc);
public sealed record ClosureDto(DateTime RequestedAtUtc, DateTime PurgeAfterUtc);
public sealed record CompanyPlanDto(string Plan, string CatalogVersion, string State, DateTime? GraceEndsAtUtc, bool ReadOnly, PlanLimitsDto Limits, PlanUsageDto Usage, ClosureDto? Closure, OperatorActionDto[] OperatorActions, bool IsOwner);
public sealed record ApiKeyDto(string Id, string Name, string Prefix, string Scope, string CreatedByUserId, DateTime CreatedAtUtc, DateTime ExpiresAtUtc, DateTime? LastUsedAtUtc, DateTime? RevokedAtUtc);
public sealed record ApiKeyListDto(ApiKeyDto[] Items);
// The secret is returned once and only its hash is stored.
public sealed record CreatedApiKeyDto(ApiKeyDto Key, string Secret);
public sealed record WebhookDto(string Id, string Url, bool Enabled, string? DisabledReason, DateTime CreatedAtUtc, string CreatedByUserId, string? LastDeliveryState, int? LastStatusCode, DateTime? LastDeliveryAtUtc);
public sealed record WebhookListDto(WebhookDto[] Items);
public sealed record CreatedWebhookDto(WebhookDto Webhook, string Secret);
public interface IWorkspacePlatform
{
    Task<CompanyPlanDto> PlanAsync(WorkspaceReadContext context, CancellationToken token = default);
    Task<byte[]> ExportAsync(WorkspaceWriteContext context, string password, CancellationToken token = default);
    Task RequestClosureAsync(WorkspaceWriteContext context, string companyName, string password, CancellationToken token = default);
    Task CancelClosureAsync(WorkspaceWriteContext context, string password, CancellationToken token = default);
    Task<ApiKeyListDto> ApiKeysAsync(WorkspaceReadContext context, CancellationToken token = default);
    Task<CreatedApiKeyDto> CreateApiKeyAsync(WorkspaceWriteContext context, string name, string scope, int expiresInDays, string password, CancellationToken token = default);
    Task RevokeApiKeyAsync(WorkspaceWriteContext context, long keyId, CancellationToken token = default);
    Task<WebhookListDto> WebhooksAsync(WorkspaceReadContext context, CancellationToken token = default);
    Task<CreatedWebhookDto> CreateWebhookAsync(WorkspaceWriteContext context, string url, string password, CancellationToken token = default);
    Task DeleteWebhookAsync(WorkspaceWriteContext context, long webhookId, CancellationToken token = default);
}
