namespace TaskFlow.Domain.Entities;

public enum AttachmentState { Quarantined, Available, Rejected, Deleted }
// Metadata only. Bytes live outside the web root under a random key that never contains the file name.
public sealed class Attachment : IVersionedResource
{
    public const int MaxBytes = 10 * 1024 * 1024, PerTask = 20;
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long ProjectId { get; set; }
    public long TaskId { get; set; }
    public long UploaderId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string StorageKey { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public AttachmentState State { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public DateTime? PurgedAtUtc { get; set; }
    public long Version { get; set; } = 1;
}
public enum PlanState { Active, Grace, ReadOnly }
// No row means the Pilot plan. Only an operator command writes this table; there is no self-upgrade.
public sealed class WorkspacePlan : IVersionedResource
{
    public long WorkspaceId { get; set; }
    public string PlanKey { get; set; } = "Pilot";
    public PlanState State { get; set; }
    public DateTime? GraceEndsAtUtc { get; set; }
    public long Version { get; set; } = 1;
}
public sealed class WorkspaceClosure
{
    public const int GraceDays = 30;
    public long WorkspaceId { get; set; }
    public long RequestedByUserId { get; set; }
    public DateTime RequestedAtUtc { get; set; }
    public DateTime PurgeAfterUtc { get; set; }
}
// Deliberately has no company foreign key: the record of an operator action must outlive a purge.
public sealed class OperatorAction
{
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public string Operator { get; set; } = "";
    public string Action { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
}
public enum ApiKeyScope { Read, Write }
public sealed class ApiKey
{
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long CreatedByUserId { get; set; }
    public string Name { get; set; } = "";
    public string Prefix { get; set; } = "";
    public string SecretHash { get; set; } = "";
    public ApiKeyScope Scope { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? LastUsedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
}
public sealed class Webhook
{
    public const int DisableAfterFailures = 5;
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long CreatedByUserId { get; set; }
    public string Url { get; set; } = "";
    public string ProtectedSecret { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string? DisabledReason { get; set; }
    public int ConsecutiveFailures { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
}
public enum WebhookDeliveryState { Pending, Leased, Succeeded, Failed, Skipped }
public sealed class WebhookDelivery
{
    public const int MaxAttempts = 5;
    public long Id { get; set; }
    public long WorkspaceId { get; set; }
    public long WebhookId { get; set; }
    public long EventId { get; set; }
    public OutboxEvent Event { get; set; } = null!;
    public WebhookDeliveryState State { get; set; }
    public int Attempts { get; set; }
    public DateTime AvailableAtUtc { get; set; }
    public string? LeaseToken { get; set; }
    public int? StatusCode { get; set; }
    public string? FailureCode { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
}
