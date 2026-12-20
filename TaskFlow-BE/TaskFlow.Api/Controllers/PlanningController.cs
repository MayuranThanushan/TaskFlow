using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Api.Contracts;
using TaskFlow.Api.Filters;
using TaskFlow.Application.Features.Planning;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Application.Features.Workspaces;
namespace TaskFlow.Api.Controllers;

[Authorize, ApiController, Route("api/v2/workspaces/{workspaceId}")]
[CompanyFeature("Planning:Enabled"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlanningController(IPlanning planning) : ControllerBase
{
    private static long Id(string? text) => WorkspaceReadFilter.TryId(text, out var id) ? id : throw new ProjectAccessException(ProjectAccessDecision.NotFound);
    private static long Pick(string? text, string field) => WorkspaceReadFilter.TryId(text, out var id) ? id : throw new TaskValidationException(field, "Supply a positive decimal string ID.");
    private static long Version(string? text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : throw new TaskValidationException("expectedVersion", "Reload the current revision.");
    private static DateTime Bound(string text, string field) => Regex.IsMatch(text, ContractSchemaTransformer.TimestampPattern) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
        ? date.UtcDateTime : throw new TaskValidationException(field, "Supply an ISO timestamp with a timezone.");
    private WorkspaceReadContext Scope(string workspace) => new(Id(User.FindFirstValue(ClaimTypes.NameIdentifier)), Id(workspace));
    private void Only(params string[] allowed) { if (Request.Query.Any(q => !allowed.Contains(q.Key, StringComparer.OrdinalIgnoreCase) || q.Value.Count != 1)) throw new TaskValidationException("query", "Unsupported or repeated query parameter."); }

    [HttpGet("projects/{projectId}/planning"), ProducesResponseType<ProjectPlanDto>(200)]
    public async Task<IActionResult> Project(string workspaceId, string projectId, CancellationToken token) { Only(); return Ok(await planning.ProjectAsync(Scope(workspaceId), Id(projectId), token)); }
    [HttpGet("projects/{projectId}/planning/tasks"), ProducesResponseType<ProjectPlanTasksDto>(200)]
    public async Task<IActionResult> Tasks(string workspaceId, string projectId, CancellationToken token) { Only(); return Ok(await planning.TasksAsync(Scope(workspaceId), Id(projectId), token)); }
    [HttpGet("projects/{projectId}/calendar"), ProducesResponseType<ProjectCalendarDto>(200)]
    public async Task<IActionResult> Calendar(string workspaceId, string projectId, [FromQuery, Required] string fromUtc, [FromQuery, Required] string toUtc, CancellationToken token)
    { Only("fromUtc", "toUtc"); return Ok(await planning.CalendarAsync(Scope(workspaceId), Id(projectId), Bound(fromUtc, "fromUtc"), Bound(toUtc, "toUtc"), token)); }
    [HttpPut("projects/{projectId}/planning/wip"), ProducesResponseType<ProjectPlanDto>(200)]
    public async Task<IActionResult> Wip(string workspaceId, string projectId, PlanWipRequest r, CancellationToken token) { Only(); return Ok(await planning.SetWipAsync(Scope(workspaceId), Id(projectId), r.WipLimit, Version(r.ExpectedVersion), token)); }
    [HttpPost("projects/{projectId}/labels"), ProducesResponseType<ProjectPlanDto>(200)]
    public async Task<IActionResult> CreateLabel(string workspaceId, string projectId, LabelCreateRequest r, CancellationToken token) { Only(); return Ok(await planning.SaveLabelAsync(Scope(workspaceId), Id(projectId), null, r.Name, r.Color, null, token)); }
    [HttpPut("projects/{projectId}/labels/{labelId}"), ProducesResponseType<ProjectPlanDto>(200)]
    public async Task<IActionResult> UpdateLabel(string workspaceId, string projectId, string labelId, LabelUpdateRequest r, CancellationToken token) { Only(); return Ok(await planning.SaveLabelAsync(Scope(workspaceId), Id(projectId), Id(labelId), r.Name, r.Color, Version(r.ExpectedVersion), token)); }
    [HttpDelete("projects/{projectId}/labels/{labelId}"), ProducesResponseType<ProjectPlanDto>(200)]
    public async Task<IActionResult> DeleteLabel(string workspaceId, string projectId, string labelId, PlanRevisionRequest r, CancellationToken token) { Only(); return Ok(await planning.DeleteLabelAsync(Scope(workspaceId), Id(projectId), Id(labelId), Version(r.ExpectedVersion), token)); }
    [HttpPost("projects/{projectId}/milestones"), ProducesResponseType<ProjectPlanDto>(200)]
    public async Task<IActionResult> CreateMilestone(string workspaceId, string projectId, MilestoneCreateRequest r, CancellationToken token) { Only(); return Ok(await planning.SaveMilestoneAsync(Scope(workspaceId), Id(projectId), null, r.Name, r.DueDate!.Value, false, null, token)); }
    [HttpPut("projects/{projectId}/milestones/{milestoneId}"), ProducesResponseType<ProjectPlanDto>(200)]
    public async Task<IActionResult> UpdateMilestone(string workspaceId, string projectId, string milestoneId, MilestoneUpdateRequest r, CancellationToken token) { Only(); return Ok(await planning.SaveMilestoneAsync(Scope(workspaceId), Id(projectId), Id(milestoneId), r.Name, r.DueDate!.Value, r.Completed!.Value, Version(r.ExpectedVersion), token)); }
    [HttpDelete("projects/{projectId}/milestones/{milestoneId}"), ProducesResponseType<ProjectPlanDto>(200)]
    public async Task<IActionResult> DeleteMilestone(string workspaceId, string projectId, string milestoneId, PlanRevisionRequest r, CancellationToken token) { Only(); return Ok(await planning.DeleteMilestoneAsync(Scope(workspaceId), Id(projectId), Id(milestoneId), Version(r.ExpectedVersion), token)); }

    [HttpGet("tasks/{taskId}/plan"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> Plan(string workspaceId, string taskId, CancellationToken token) { Only(); return Ok(await planning.TaskAsync(Scope(workspaceId), Id(taskId), token)); }
    [HttpPut("tasks/{taskId}/labels"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> SetLabels(string workspaceId, string taskId, TaskLabelsRequest r, CancellationToken token) { Only(); return Ok(await planning.SetLabelsAsync(Scope(workspaceId), Id(taskId), r.LabelIds.Select(id => Pick(id, "labelIds")).ToArray(), token)); }
    [HttpPut("tasks/{taskId}/milestone"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> SetMilestone(string workspaceId, string taskId, TaskMilestoneRequest r, CancellationToken token) { Only(); return Ok(await planning.SetMilestoneAsync(Scope(workspaceId), Id(taskId), r.MilestoneId is null ? null : Pick(r.MilestoneId, "milestoneId"), token)); }
    [HttpPost("tasks/{taskId}/checklist"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> AddChecklistItem(string workspaceId, string taskId, ChecklistCreateRequest r, CancellationToken token) { Only(); return Ok(await planning.SaveChecklistAsync(Scope(workspaceId), Id(taskId), null, r.Text, false, null, token)); }
    [HttpPut("tasks/{taskId}/checklist/{itemId}"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> UpdateChecklistItem(string workspaceId, string taskId, string itemId, ChecklistUpdateRequest r, CancellationToken token) { Only(); return Ok(await planning.SaveChecklistAsync(Scope(workspaceId), Id(taskId), Id(itemId), r.Text, r.IsDone!.Value, Version(r.ExpectedVersion), token)); }
    [HttpDelete("tasks/{taskId}/checklist/{itemId}"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> DeleteChecklistItem(string workspaceId, string taskId, string itemId, PlanRevisionRequest r, CancellationToken token) { Only(); return Ok(await planning.DeleteChecklistAsync(Scope(workspaceId), Id(taskId), Id(itemId), Version(r.ExpectedVersion), token)); }
    [HttpPost("tasks/{taskId}/links"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> Link(string workspaceId, string taskId, TaskLinkRequest r, CancellationToken token) { Only(); return Ok(await planning.LinkAsync(Scope(workspaceId), Id(taskId), r.Kind, Pick(r.TargetTaskId, "targetTaskId"), token)); }
    [HttpDelete("tasks/{taskId}/links/{linkId}"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> Unlink(string workspaceId, string taskId, string linkId, CancellationToken token) { Only(); return Ok(await planning.UnlinkAsync(Scope(workspaceId), Id(taskId), Id(linkId), token)); }
    [HttpPut("tasks/{taskId}/recurrence"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> SetRecurrence(string workspaceId, string taskId, RecurrenceRequest r, CancellationToken token) { Only(); return Ok(await planning.SetRecurrenceAsync(Scope(workspaceId), Id(taskId), new(r.Frequency, r.Interval, r.TimeZone, r.AnchorDate!.Value, TimeOnly.ParseExact(r.LocalTime, "HH:mm", CultureInfo.InvariantCulture), r.EndsOn, Version(r.ExpectedVersion)), token)); }
    [HttpDelete("tasks/{taskId}/recurrence"), ProducesResponseType<TaskPlanDto>(200)]
    public async Task<IActionResult> StopRecurrence(string workspaceId, string taskId, PlanRevisionRequest r, CancellationToken token) { Only(); return Ok(await planning.StopRecurrenceAsync(Scope(workspaceId), Id(taskId), Version(r.ExpectedVersion), token)); }
}
public class PlanRevisionRequest { [Required, RegularExpression("^(0|[1-9][0-9]{0,18})$")] public string ExpectedVersion { get; set; } = ""; }
public sealed class PlanWipRequest : PlanRevisionRequest { [Range(1, 100)] public int? WipLimit { get; set; } }
public sealed class LabelCreateRequest { [Required, StringLength(40)] public string Name { get; set; } = ""; [Required] public string Color { get; set; } = ""; }
public sealed class LabelUpdateRequest : PlanRevisionRequest { [Required, StringLength(40)] public string Name { get; set; } = ""; [Required] public string Color { get; set; } = ""; }
public sealed class MilestoneCreateRequest { [Required, StringLength(120)] public string Name { get; set; } = ""; [Required] public DateOnly? DueDate { get; set; } }
public sealed class MilestoneUpdateRequest : PlanRevisionRequest { [Required, StringLength(120)] public string Name { get; set; } = ""; [Required] public DateOnly? DueDate { get; set; } [Required] public bool? Completed { get; set; } }
public sealed class TaskLabelsRequest { [Required, MaxLength(10)] public string[] LabelIds { get; set; } = []; }
public sealed class TaskMilestoneRequest { public string? MilestoneId { get; set; } }
public sealed class ChecklistCreateRequest { [Required, StringLength(300)] public string Text { get; set; } = ""; }
public sealed class ChecklistUpdateRequest : PlanRevisionRequest { [Required, StringLength(300)] public string Text { get; set; } = ""; [Required] public bool? IsDone { get; set; } }
public sealed class TaskLinkRequest { [Required] public string Kind { get; set; } = ""; [Required] public string TargetTaskId { get; set; } = ""; }
public sealed class RecurrenceRequest : PlanRevisionRequest
{
    [Required] public string Frequency { get; set; } = "";
    [Range(1, 52)] public int Interval { get; set; } = 1;
    [Required, StringLength(100)] public string TimeZone { get; set; } = "";
    [Required] public DateOnly? AnchorDate { get; set; }
    [Required, RegularExpression("^([01][0-9]|2[0-3]):[0-5][0-9]$")] public string LocalTime { get; set; } = "";
    public DateOnly? EndsOn { get; set; }
}
