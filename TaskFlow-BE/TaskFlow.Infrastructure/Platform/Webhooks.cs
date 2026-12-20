using System.Data;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Application.Features.Workspaces;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Workspaces;
namespace TaskFlow.Infrastructure.Platform;

public static class WebhookPolicy
{
    public const string ProtectorPurpose = "TaskFlow.Webhooks.v1";
    public static Uri Url(string? text)
    {
        if (text is not { Length: > 0 and <= 500 } || !Uri.TryCreate(text, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length > 0 || url.Fragment.Length > 0
            || url.HostNameType != UriHostNameType.Dns || !url.Host.Contains('.') || url.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
            throw new TaskValidationException("url", "Use a public https:// address with a host name, without a port, credentials or fragment.");
        return url;
    }
    // Deny by default: anything that is not ordinary global unicast is treated as internal.
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
            return !(b[0] is 0 or 10 or 127 or >= 224 || b[0] == 100 && b[1] is >= 64 and <= 127 || b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] is >= 16 and <= 31
                || b[0] == 192 && (b[1] == 168 || b[1] == 0 && b[2] is 0 or 2 || b[1] == 88 && b[2] == 99) || b[0] == 198 && (b[1] is 18 or 19 || b[1] == 51 && b[2] == 100) || b[0] == 203 && b[1] == 0 && b[2] == 113);
        // 2000::/3 only, excluding documentation, Teredo and 6to4 ranges that can embed private IPv4 targets.
        return (b[0] & 0xE0) == 0x20 && !(b[0] == 0x20 && b[1] == 0x01 && (b[2] == 0x0D && b[3] == 0xB8 || b[2] == 0 && b[3] == 0)) && !(b[0] == 0x20 && b[1] == 0x02);
    }
    public static string Sign(string secret, long timestamp, string body) => $"t={timestamp},v1={Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + "." + body)))}";
    // Connect to the exact address that was checked, so a second DNS answer cannot redirect the request.
    public static HttpClient CreateClient() => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(5), PooledConnectionLifetime = TimeSpan.FromMinutes(1),
        ConnectCallback = async (context, token) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
            if (addresses.Length == 0 || addresses.Any(a => !IsPublic(a))) throw new HttpRequestException("Destination is not public.");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try { await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, token); return new NetworkStream(socket, true); } catch { socket.Dispose(); throw; }
        }
    }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 4096 };
}
public interface IWebhookTransport { Task<int> PostAsync(Uri url, string body, string signature, string eventId, CancellationToken token); }
public sealed class WebhookTransport : IWebhookTransport, IDisposable
{
    private readonly HttpClient client = WebhookPolicy.CreateClient();
    public async Task<int> PostAsync(Uri url, string body, string signature, string eventId, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("TaskFlow-Signature", signature); request.Headers.Add("TaskFlow-Event-Id", eventId); request.Headers.UserAgent.ParseAdd("TaskFlow-Webhooks/1");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token); return (int)response.StatusCode; // The response body is never read or stored.
    }
    public void Dispose() => client.Dispose();
}
public sealed class WebhookPump(TaskFlowDbContext db, ProjectScope scope, IWebhookTransport transport, IDataProtectionProvider protection, TimeProvider clock)
{
    // Rows are added with the business event, in its transaction; nothing is sent from a request thread.
    public static async Task CaptureAsync(TaskFlowDbContext db, OutboxEvent message, CancellationToken token)
    {
        if (!message.Kind.StartsWith("Project.", StringComparison.Ordinal)) return;
        foreach (var id in await db.Webhooks.AsNoTracking().Where(w => w.WorkspaceId == message.WorkspaceId && w.Enabled && w.DeletedAtUtc == null).Select(w => w.Id).ToArrayAsync(token))
            db.WebhookDeliveries.Add(new() { WorkspaceId = message.WorkspaceId, WebhookId = id, Event = message, AvailableAtUtc = message.CreatedAtUtc });
    }
    public async Task<int> RunAsync(int limit = 25, CancellationToken token = default)
    {
        var count = 0; while (count < limit && await Next(token)) count++; return count;
    }
    private async Task<bool> Next(CancellationToken token)
    {
        db.ChangeTracker.Clear(); var now = clock.GetUtcNow().UtcDateTime; WebhookDelivery? work;
        await using (var claim = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token))
        {
            work = (await db.WebhookDeliveries.FromSqlInterpolated($"SELECT * FROM `WebhookDeliveries` WHERE `State` IN ('Pending','Leased') AND `AvailableAtUtc` <= {now} ORDER BY `AvailableAtUtc`,`Id` LIMIT 1 FOR UPDATE SKIP LOCKED").ToListAsync(token)).SingleOrDefault();
            if (work is null) { await claim.CommitAsync(token); return false; }
            // AvailableAtUtc doubles as the lease expiry, so a crashed sender is retried after one minute.
            work.State = WebhookDeliveryState.Leased; work.Attempts++; work.LeaseToken = Guid.NewGuid().ToString("N"); work.AvailableAtUtc = now.AddMinutes(1);
            await db.SaveChangesAsync(token); await claim.CommitAsync(token);
        }
        var lease = work.LeaseToken; var hook = await db.Webhooks.AsNoTracking().SingleAsync(w => w.Id == work.WebhookId, token); var message = await db.OutboxEvents.AsNoTracking().SingleAsync(e => e.Id == work.EventId, token);
        int? status = null; string? failure = null; var skipped = false;
        if (!hook.Enabled || hook.DeletedAtUtc is not null) { skipped = true; failure = "webhook.disabled"; }
        else if (!await Visible(hook, message, token)) { skipped = true; failure = "project.not_visible"; }
        else
        {
            var body = JsonSerializer.Serialize(new { id = message.MessageId, type = message.Kind, schemaVersion = message.SchemaVersion, occurredAtUtc = message.CreatedAtUtc, companyId = ProjectScope.Id(message.WorkspaceId), projectId = message.ProjectId?.ToString(System.Globalization.CultureInfo.InvariantCulture), taskId = message.TaskId?.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            try
            {
                var secret = protection.CreateProtector(WebhookPolicy.ProtectorPurpose).Unprotect(hook.ProtectedSecret);
                status = await transport.PostAsync(new Uri(hook.Url), body, WebhookPolicy.Sign(secret, clock.GetUtcNow().ToUnixTimeSeconds(), body), message.MessageId, token); if (status is < 200 or > 299) failure = "http.status";
            }
            catch (Exception error) when (error is HttpRequestException or IOException || error is OperationCanceledException && !token.IsCancellationRequested) { failure = error is OperationCanceledException ? "http.timeout" : "http.unreachable"; }
            catch (CryptographicException) { failure = "secret.unavailable"; }
        }
        await using var finish = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token); db.ChangeTracker.Clear();
        var row = (await db.WebhookDeliveries.FromSqlInterpolated($"SELECT * FROM `WebhookDeliveries` WHERE `Id`={work.Id} FOR UPDATE").ToListAsync(token)).SingleOrDefault();
        if (row is null || row.State != WebhookDeliveryState.Leased || row.LeaseToken != lease) { await finish.CommitAsync(token); return true; }
        now = clock.GetUtcNow().UtcDateTime; row.LeaseToken = null; row.StatusCode = status; row.FailureCode = failure;
        if (failure is null) { row.State = WebhookDeliveryState.Succeeded; row.CompletedAtUtc = now; }
        else if (skipped) { row.State = WebhookDeliveryState.Skipped; row.CompletedAtUtc = now; }
        else if (row.Attempts >= WebhookDelivery.MaxAttempts) { row.State = WebhookDeliveryState.Failed; row.CompletedAtUtc = now; }
        else { row.State = WebhookDeliveryState.Pending; row.AvailableAtUtc = now.AddSeconds(30 * Math.Pow(4, row.Attempts - 1)); } // 30s, 2m, 8m, 32m
        await db.SaveChangesAsync(token);
        if (row.State == WebhookDeliveryState.Succeeded) await db.Webhooks.Where(w => w.Id == hook.Id).ExecuteUpdateAsync(s => s.SetProperty(w => w.ConsecutiveFailures, 0), token);
        if (row.State == WebhookDeliveryState.Failed)
        {
            await db.Webhooks.Where(w => w.Id == hook.Id).ExecuteUpdateAsync(s => s.SetProperty(w => w.ConsecutiveFailures, w => w.ConsecutiveFailures + 1), token);
            await db.Webhooks.Where(w => w.Id == hook.Id && w.ConsecutiveFailures >= Webhook.DisableAfterFailures).ExecuteUpdateAsync(s => s.SetProperty(w => w.Enabled, false).SetProperty(w => w.DisabledReason, "delivery_failed"), token);
        }
        await finish.CommitAsync(token); return true;
    }
    // The creator's current access decides what leaves the company, including private projects.
    private async Task<bool> Visible(Webhook hook, OutboxEvent message, CancellationToken token)
    {
        if (message.ProjectId is not { } project) return false;
        try { await scope.ProjectAsync(new WorkspaceReadContext(hook.CreatedByUserId, hook.WorkspaceId), project, token); return true; } catch (ProjectAccessException) { return false; }
    }
}
public sealed class WebhookWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<WebhookWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!configuration.GetValue<bool>("Integrations:WebhookDeliveryEnabled")) return;
        while (!stop.IsCancellationRequested)
        {
            try { await using var services = scopes.CreateAsyncScope(); await services.ServiceProvider.GetRequiredService<WebhookPump>().RunAsync(token: stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(new EventId(3621, "webhooks.failure"), "Webhook cycle failed ({ExceptionType}); details withheld", error.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(10), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
