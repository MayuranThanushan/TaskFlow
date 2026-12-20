using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Workspaces;
namespace TaskFlow.Api.Filters;

// Feature flag, company admission and task/project visibility run before binding, so an
// outsider always sees 404 rather than validation details about another company's resource.
[AttributeUsage(AttributeTargets.Class)]
public sealed class CompanyFeatureAttribute(params string[] flags) : Attribute, IAsyncResourceFilter
{
    private static readonly string[] Base = ["WorkspaceReads:Enabled", "WorkspaceWrites:Enabled", "WorkspaceLifecycle:Enabled"];
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext; var config = http.RequestServices.GetRequiredService<IConfiguration>();
        if (!Base.Concat(flags).All(flag => config.GetValue<bool>(flag))) { context.Result = new NotFoundResult(); return; }
        long Route(string name) => WorkspaceReadFilter.TryId(Convert.ToString(context.RouteData.Values[name]), out var id) ? id : throw new ProjectAccessException(ProjectAccessDecision.NotFound);
        if (!WorkspaceReadFilter.TryId(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) throw new ProjectAccessException(ProjectAccessDecision.Unauthenticated);
        var reads = http.RequestServices.GetRequiredService<IWorkspaceReads>(); var scope = new WorkspaceReadContext(actor, Route("workspaceId"));
        if (context.RouteData.Values.ContainsKey("taskId")) await reads.TaskAsync(scope, Route("taskId"), http.RequestAborted);
        else if (context.RouteData.Values.ContainsKey("projectId")) await reads.ProjectAsync(scope, Route("projectId"), http.RequestAborted);
        else await reads.AuthorizeAsync(scope, http.RequestAborted);
        await next();
    }
}
