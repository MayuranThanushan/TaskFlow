using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskFlow.Domain.Entities;
namespace TaskFlow.Infrastructure.Persistence.Configurations;

// Attachment project/task parents are enforced by a composite foreign key added in the Platform migration.
public sealed class PlatformConfiguration : IEntityTypeConfiguration<Attachment>, IEntityTypeConfiguration<WorkspacePlan>, IEntityTypeConfiguration<WorkspaceClosure>,
    IEntityTypeConfiguration<OperatorAction>, IEntityTypeConfiguration<ApiKey>, IEntityTypeConfiguration<Webhook>, IEntityTypeConfiguration<WebhookDelivery>
{
    public void Configure(EntityTypeBuilder<Attachment> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Version).IsConcurrencyToken().HasDefaultValue(1L);
        b.Property(x => x.FileName).HasMaxLength(200); b.Property(x => x.ContentType).HasMaxLength(100); b.Property(x => x.StorageKey).HasMaxLength(64); b.Property(x => x.Sha256).HasMaxLength(64);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(12);
        b.HasIndex(x => x.StorageKey).IsUnique(); b.HasIndex(x => new { x.WorkspaceId, x.ProjectId, x.TaskId, x.Id }); b.HasIndex(x => new { x.State, x.PurgedAtUtc });
        b.HasOne<WorkspaceMembership>().WithMany().HasForeignKey(x => new { x.WorkspaceId, UserId = x.UploaderId });
        b.ToTable(t => t.HasCheckConstraint("CK_Attachments_Size", "`SizeBytes` BETWEEN 1 AND 10485760"));
    }
    public void Configure(EntityTypeBuilder<WorkspacePlan> b)
    {
        b.HasKey(x => x.WorkspaceId); b.Property(x => x.WorkspaceId).ValueGeneratedNever(); b.Property(x => x.PlanKey).HasMaxLength(20);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(12); b.Property(x => x.Version).IsConcurrencyToken().HasDefaultValue(1L);
        b.HasOne<Workspace>().WithOne().HasForeignKey<WorkspacePlan>(x => x.WorkspaceId);
    }
    public void Configure(EntityTypeBuilder<WorkspaceClosure> b)
    {
        b.HasKey(x => x.WorkspaceId); b.Property(x => x.WorkspaceId).ValueGeneratedNever();
        b.HasOne<WorkspaceMembership>().WithMany().HasForeignKey(x => new { x.WorkspaceId, UserId = x.RequestedByUserId });
    }
    public void Configure(EntityTypeBuilder<OperatorAction> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Operator).HasMaxLength(80); b.Property(x => x.Action).HasMaxLength(40); b.Property(x => x.Reason).HasMaxLength(200);
        b.HasIndex(x => new { x.WorkspaceId, x.Id });
    }
    public void Configure(EntityTypeBuilder<ApiKey> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Name).HasMaxLength(80); b.Property(x => x.Prefix).HasMaxLength(16); b.Property(x => x.SecretHash).HasMaxLength(64);
        b.Property(x => x.Scope).HasConversion<string>().HasMaxLength(8); b.HasIndex(x => x.SecretHash).IsUnique();
        b.HasOne<WorkspaceMembership>().WithMany().HasForeignKey(x => new { x.WorkspaceId, UserId = x.CreatedByUserId });
    }
    public void Configure(EntityTypeBuilder<Webhook> b)
    {
        b.HasKey(x => x.Id); b.HasAlternateKey(x => new { x.WorkspaceId, x.Id }); b.Property(x => x.Url).HasMaxLength(500); b.Property(x => x.ProtectedSecret).HasMaxLength(1000);
        b.Property(x => x.DisabledReason).HasMaxLength(40);
        b.HasOne<WorkspaceMembership>().WithMany().HasForeignKey(x => new { x.WorkspaceId, UserId = x.CreatedByUserId });
    }
    public void Configure(EntityTypeBuilder<WebhookDelivery> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.State).HasConversion<string>().HasMaxLength(12); b.Property(x => x.LeaseToken).HasMaxLength(32); b.Property(x => x.FailureCode).HasMaxLength(40);
        b.HasIndex(x => new { x.WebhookId, x.EventId }).IsUnique(); b.HasIndex(x => new { x.State, x.AvailableAtUtc, x.Id });
        b.HasOne<Webhook>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.WebhookId }).HasPrincipalKey(x => new { x.WorkspaceId, x.Id });
        b.HasOne(x => x.Event).WithMany().HasForeignKey(x => new { x.WorkspaceId, x.EventId }).HasPrincipalKey(x => new { x.WorkspaceId, x.Id });
    }
}
