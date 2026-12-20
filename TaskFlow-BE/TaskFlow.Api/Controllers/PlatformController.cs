using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaskFlow.Api.Filters;
using TaskFlow.Application.Features.Platform;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Application.Features.Workspaces;
using TaskFlow.Domain.Entities;
namespace TaskFlow.Api.Controllers;

public abstract class CompanyControllerBase : ControllerBase
{
    protected static long Id(string? text) => WorkspaceReadFilter.TryId(text, out var id) ? id : throw new ProjectAccessException(ProjectAccessDecision.NotFound);
    protected static long Version(string? text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : throw new TaskValidationException("expectedVersion", "Reload the current revision.");
    protected WorkspaceReadContext Read(string workspace) => new(Id(User.FindFirstValue(ClaimTypes.NameIdentifier)), Id(workspace));
    protected WorkspaceWriteContext Write(string workspace) => new(Id(User.FindFirstValue(ClaimTypes.NameIdentifier)), Id(workspace));
}

[Authorize, ApiController, Route("api/v2/workspaces/{workspaceId}/tasks/{taskId}/attachments")]
[CompanyFeature("Attachments:Enabled"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AttachmentsController(IAttachments attachments) : CompanyControllerBase
{
    [HttpGet, ProducesResponseType<AttachmentListDto>(200)]
    public async Task<IActionResult> List(string workspaceId, string taskId, CancellationToken token) => Ok(await attachments.ListAsync(Read(workspaceId), Id(taskId), token));
    [HttpPost, Consumes("multipart/form-data"), RequestSizeLimit(Attachment.MaxBytes + 64 * 1024), RequestFormLimits(MultipartBodyLengthLimit = Attachment.MaxBytes + 64 * 1024), ProducesResponseType<AttachmentListDto>(200)]
    public async Task<IActionResult> Upload(string workspaceId, string taskId, IFormFile file, CancellationToken token)
    { await using var content = file.OpenReadStream(); return Ok(await attachments.UploadAsync(Read(workspaceId), Id(taskId), file.FileName, content, token)); }
    [HttpGet("{attachmentId}/content"), Produces("application/octet-stream"), ProducesResponseType<FileResult>(200)]
    public async Task<IActionResult> Download(string workspaceId, string taskId, string attachmentId, CancellationToken token)
    {
        var file = await attachments.OpenAsync(Read(workspaceId), Id(taskId), Id(attachmentId), token);
        // Always a download, never a page in this origin, whatever the stored type says.
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        return File(file.Content, file.ContentType, file.FileName);
    }
    [HttpDelete("{attachmentId}"), ProducesResponseType(204)]
    public async Task<IActionResult> Delete(string workspaceId, string taskId, string attachmentId, PlanRevisionRequest r, CancellationToken token)
    { await attachments.DeleteAsync(Read(workspaceId), Id(taskId), Id(attachmentId), Version(r.ExpectedVersion), token); return NoContent(); }
}

[Authorize, ApiController, Route("api/v2/workspaces/{workspaceId}")]
[CompanyFeature("Platform:Enabled"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CompanyPlanController(IWorkspacePlatform platform) : CompanyControllerBase
{
    [HttpGet("plan"), ProducesResponseType<CompanyPlanDto>(200)]
    public async Task<IActionResult> Plan(string workspaceId, CancellationToken token) => Ok(await platform.PlanAsync(Read(workspaceId), token));
    [HttpPost("export"), EnableRateLimiting("governance"), Produces("application/json"), ProducesResponseType<FileResult>(200)]
    public async Task<IActionResult> Export(string workspaceId, PasswordProofRequest r, CancellationToken token) =>
        File(await platform.ExportAsync(Write(workspaceId), r.Password, token), "application/json", $"taskflow-company-{Id(workspaceId)}.json");
    [HttpPost("closure"), EnableRateLimiting("governance"), ProducesResponseType(204)]
    public async Task<IActionResult> RequestClosure(string workspaceId, ClosureRequest r, CancellationToken token) { await platform.RequestClosureAsync(Write(workspaceId), r.CompanyName, r.Password, token); return NoContent(); }
    [HttpDelete("closure"), EnableRateLimiting("governance"), ProducesResponseType(204)]
    public async Task<IActionResult> CancelClosure(string workspaceId, PasswordProofRequest r, CancellationToken token) { await platform.CancelClosureAsync(Write(workspaceId), r.Password, token); return NoContent(); }
}

[Authorize, ApiController, Route("api/v2/workspaces/{workspaceId}")]
[CompanyFeature("Integrations:Enabled"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IntegrationsController(IWorkspacePlatform platform) : CompanyControllerBase
{
    [HttpGet("api-keys"), ProducesResponseType<ApiKeyListDto>(200)]
    public async Task<IActionResult> Keys(string workspaceId, CancellationToken token) => Ok(await platform.ApiKeysAsync(Read(workspaceId), token));
    [HttpPost("api-keys"), EnableRateLimiting("governance"), ProducesResponseType<CreatedApiKeyDto>(200)]
    public async Task<IActionResult> CreateKey(string workspaceId, ApiKeyCreateRequest r, CancellationToken token) => Ok(await platform.CreateApiKeyAsync(Write(workspaceId), r.Name, r.Scope, r.ExpiresInDays, r.Password, token));
    [HttpDelete("api-keys/{keyId}"), EnableRateLimiting("governance"), ProducesResponseType(204)]
    public async Task<IActionResult> RevokeKey(string workspaceId, string keyId, CancellationToken token) { await platform.RevokeApiKeyAsync(Write(workspaceId), Id(keyId), token); return NoContent(); }
    [HttpGet("webhooks"), ProducesResponseType<WebhookListDto>(200)]
    public async Task<IActionResult> Webhooks(string workspaceId, CancellationToken token) => Ok(await platform.WebhooksAsync(Read(workspaceId), token));
    [HttpPost("webhooks"), EnableRateLimiting("governance"), ProducesResponseType<CreatedWebhookDto>(200)]
    public async Task<IActionResult> CreateWebhook(string workspaceId, WebhookCreateRequest r, CancellationToken token) => Ok(await platform.CreateWebhookAsync(Write(workspaceId), r.Url, r.Password, token));
    [HttpDelete("webhooks/{webhookId}"), EnableRateLimiting("governance"), ProducesResponseType(204)]
    public async Task<IActionResult> DeleteWebhook(string workspaceId, string webhookId, CancellationToken token) { await platform.DeleteWebhookAsync(Write(workspaceId), Id(webhookId), token); return NoContent(); }
}
public class PasswordProofRequest { [Required, StringLength(128)] public string Password { get; set; } = ""; }
public sealed class ClosureRequest : PasswordProofRequest { [Required, StringLength(150)] public string CompanyName { get; set; } = ""; }
public sealed class ApiKeyCreateRequest : PasswordProofRequest { [Required, StringLength(80)] public string Name { get; set; } = ""; [Required] public string Scope { get; set; } = ""; [Range(1, 365)] public int ExpiresInDays { get; set; } = 90; }
public sealed class WebhookCreateRequest : PasswordProofRequest { [Required, StringLength(500)] public string Url { get; set; } = ""; }
