using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Features.Platform;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Workspaces;
namespace TaskFlow.Infrastructure.Platform;

public sealed record PlanSnapshot(string Key, PlanState State, DateTime? GraceEndsAtUtc, PlanLimitsDto Limits, bool ReadOnly);

// Reviewed in code and versioned, so limits cannot drift per environment. Prices are intentionally absent:
// no billing provider is connected and these plans are capacity tiers, not a commercial offer.
public static class PlanCatalogue
{
    public const string Version = "2026-12", Default = "Pilot";
    private const long Mb = 1024 * 1024;
    // Boards read one project's planning rows at once, so the per-project task limit stays equal across plans.
    public static readonly IReadOnlyDictionary<string, PlanLimitsDto> Plans = new Dictionary<string, PlanLimitsDto>(StringComparer.Ordinal)
    {
        [Default] = new(PilotQuotas.Members, PilotQuotas.Projects, PilotQuotas.Tasks, PilotQuotas.ProjectTasks, PilotQuotas.RetainedProjects, PilotQuotas.RetainedTasks, 250 * Mb, 5, 3),
        ["Team"] = new(100, 100, 10_000, PilotQuotas.ProjectTasks, 400, 40_000, 5_000 * Mb, 15, 10),
        ["Business"] = new(500, 400, 50_000, PilotQuotas.ProjectTasks, 1_500, 200_000, 50_000 * Mb, 50, 25)
    };
    public static async Task<PlanSnapshot> ForAsync(TaskFlowDbContext db, long workspace, CancellationToken token)
    {
        var row = await db.WorkspacePlans.AsNoTracking().SingleOrDefaultAsync(p => p.WorkspaceId == workspace, token);
        var closing = await db.WorkspaceClosures.AsNoTracking().AnyAsync(c => c.WorkspaceId == workspace, token);
        // An unknown stored plan fails closed to the smallest limits instead of unlimited use.
        var key = row is not null && Plans.ContainsKey(row.PlanKey) ? row.PlanKey : Default; var state = row?.State ?? PlanState.Active;
        var lapsed = state == PlanState.ReadOnly || state == PlanState.Grace && (row!.GraceEndsAtUtc is null || row.GraceEndsAtUtc <= db.UtcNow);
        return new(key, state, row?.GraceEndsAtUtc, Plans[key], lapsed || closing);
    }
    // Called from the single transactional outbox checkpoint that every company write passes through.
    public static async Task RequireWritableAsync(TaskFlowDbContext db, long workspace, string kind, CancellationToken token)
    {
        if (AlwaysAllowed.Contains(kind)) return;
        if ((await ForAsync(db, workspace, token)).ReadOnly) throw new CompanyReadOnlyException();
    }
    // Reducing access and leaving must keep working after a plan lapses.
    private static readonly HashSet<string> AlwaysAllowed = new(StringComparer.Ordinal)
    {
        "Company.CompanyMemberSuspended", "Company.CompanyMemberRemoved", "Company.CompanyMemberLeft", "Company.ProjectMemberRemoved", "Company.InvitationRevoked", "Company.CompanyPolicyChanged",
        "Company.CompanyOwnershipTransferred", "Company.ApiKeyRevoked", "Company.WebhookDeleted", "Company.CompanyExported", "Company.CompanyClosureRequested", "Company.CompanyClosureCancelled", "Project.MemberRemoved"
    };
}
