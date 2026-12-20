using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskFlow.Api.Filters;
using TaskFlow.Api.Middleware;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Workspaces;
namespace TaskFlow.Api.Extensions;

// A key acts as the person who created it and can never do more than they can do right now.
public sealed class ApiKeyAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, TaskFlowDbContext db, TimeProvider clock, IConfiguration configuration)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiKey", KeyClaim = "taskflow:api_key", CompanyClaim = "taskflow:api_key_company", WriteClaim = "taskflow:api_key_write", Prefix = "Bearer tfk_";
    public static bool IsKey(ClaimsPrincipal user) => user.Identity?.AuthenticationType == SchemeName;
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!configuration.GetValue<bool>("Integrations:Enabled") || header.Length != Prefix.Length + 64) return AuthenticateResult.Fail("Invalid API key.");
        var hash = WorkspaceLifecycle.HashKey(header["Bearer ".Length..]); var now = clock.GetUtcNow().UtcDateTime;
        var key = await db.ApiKeys.AsNoTracking().SingleOrDefaultAsync(k => k.SecretHash == hash && k.RevokedAtUtc == null && k.ExpiresAtUtc > now
            && db.WorkspaceMemberships.Any(m => m.WorkspaceId == k.WorkspaceId && m.UserId == k.CreatedByUserId && m.State == WorkspaceMembershipState.Active), Context.RequestAborted);
        if (key is null) return AuthenticateResult.Fail("Invalid API key.");
        if (key.LastUsedAtUtc is null || key.LastUsedAtUtc < now.AddMinutes(-5)) await db.ApiKeys.Where(k => k.Id == key.Id).ExecuteUpdateAsync(s => s.SetProperty(k => k.LastUsedAtUtc, now), Context.RequestAborted);
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, ProjectScope.Id(key.CreatedByUserId)), new(KeyClaim, ProjectScope.Id(key.Id)), new(CompanyClaim, ProjectScope.Id(key.WorkspaceId)) };
        if (key.Scope == ApiKeyScope.Write) claims.Add(new(WriteClaim, "1"));
        return AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
    }
}
// Deny by default: keys reach project work in their own company only, never accounts, membership, policy or key management.
public sealed partial class ApiKeyBoundaryFilter : IAuthorizationFilter, IOrderedFilter
{
    public int Order => 300;
    [GeneratedRegex("^/api/v2/workspaces/(?<company>[1-9][0-9]{0,18})/(?<area>projects|tasks|work|dashboard|activity)(?<rest>/.*)?$")] private static partial Regex Allowed();
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext; if (!ApiKeyAuthenticationHandler.IsKey(http.User)) return;
        var match = Allowed().Match(http.Request.Path.Value ?? ""); int? status = null;
        if (!match.Success) status = 403;
        else if (match.Groups["company"].Value != http.User.FindFirstValue(ApiKeyAuthenticationHandler.CompanyClaim)) status = 404;
        else if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
            && (http.User.FindFirst(ApiKeyAuthenticationHandler.WriteClaim) is null || match.Groups["rest"].Value.Contains("/members", StringComparison.OrdinalIgnoreCase) || match.Groups["rest"].Value.Contains("/ownership", StringComparison.OrdinalIgnoreCase))) status = 403;
        if (status is { } denied) throw new ProjectAccessException(denied == 404 ? ProjectAccessDecision.NotFound : ProjectAccessDecision.Forbidden);
    }
}
