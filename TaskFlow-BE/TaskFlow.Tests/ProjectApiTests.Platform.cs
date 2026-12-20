using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Platform;
using TaskFlow.Tests.Fixtures;
namespace TaskFlow.Tests;
public sealed partial class ProjectApiTests
{
    private const string TestPassword = "Project-Tests-Password123!";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private async Task<(ProjectHost Host, Companies Companies, string Files)> PlatformHost(params (string, string)[] extra)
    {
        var files = Path.Combine(Path.GetTempPath(), "taskflow-tests-" + Guid.NewGuid().ToString("N"));
        var host = new ProjectHost(fixture, true, true, true) { Settings = { ["Planning:Enabled"] = "true", ["Attachments:Enabled"] = "true", ["Attachments:Directory"] = files, ["Platform:Enabled"] = "true", ["Integrations:Enabled"] = "true" } };
        foreach (var (key, value) in extra) host.Settings[key] = value;
        await host.InitializeAsync(); return (host, await SeedCompanies(host), files);
    }
    private static async Task<HttpResponseMessage> Upload(HttpClient client, string path, string name, byte[] bytes)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf")).GetProperty("requestToken").GetString();
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", name } } }; request.Headers.Add("X-CSRF-TOKEN", token); return await client.SendAsync(request);
    }
    // Minimal clamd stand-in speaking the INSTREAM protocol.
    private sealed class FakeClam : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0); public string Reply = "stream: OK\0"; public int Port => ((IPEndPoint)listener.LocalEndpoint).Port; public int Bytes;
        public FakeClam() { listener.Start(); _ = Loop(); }
        private async Task Loop()
        {
            try
            {
                while (true)
                {
                    using var client = await listener.AcceptTcpClientAsync(); await using var stream = client.GetStream(); await stream.ReadExactlyAsync(new byte[10]); var size = new byte[4];
                    while (true) { await stream.ReadExactlyAsync(size); var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(size); if (length == 0) break; await stream.ReadExactlyAsync(new byte[length]); Bytes += length; }
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(Reply));
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or EndOfStreamException or IOException) { }
        }
        public void Dispose() => listener.Dispose();
    }

    [MySqlFact]
    public async Task AttachmentsStayQuarantinedWithoutAScannerAndAreReleasedOnlyWhenClean()
    {

        using var live = new FakeClam(); var (host, c, files) = await PlatformHost(("Attachments:AllowUnscannedInDevelopment", "true")); await using var _ = host;
        using var owner = await host.LoginAsync(0); using var outsider = await host.LoginAsync(1); var path = TaskPath(c, c.TaskA.Id) + "/attachments";
        // The development-only switch must not work in any other environment.
        var list = await Body(await Upload(owner, path, "../../plan.png", Png)); var item = list.GetProperty("items")[0]; var id = item.GetProperty("id").GetString();
        Assert.Equal("plan.png", item.GetProperty("fileName").GetString()); Assert.Equal("Quarantined", item.GetProperty("state").GetString());
        await Problem(await owner.GetAsync(path + "/" + id + "/content"), HttpStatusCode.NotFound);
        async Task<AttachmentSweep> Sweep(string reply)
        {
            live.Reply = reply; var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Attachments:ClamAvHost"] = "127.0.0.1", ["Attachments:ClamAvPort"] = live.Port.ToString() }).Build();
            await using var db = fixture.CreateContext(); return await new AttachmentSweeper(db, host.Services.GetRequiredService<IFileStore>(), new ClamAvScanner(config), host.Clock).RunAsync();
        }
        Assert.Equal(0, (await Sweep("ERROR\0")).Released); Assert.Equal(1, (await Sweep("stream: OK\0")).Released); Assert.True(live.Bytes >= Png.Length);
        using var download = await owner.GetAsync(path + "/" + id + "/content"); Assert.Equal(Png, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType); Assert.Contains("sandbox", string.Join(' ', download.Headers.GetValues("Content-Security-Policy")));
        await Problem(await outsider.GetAsync(path + "/" + id + "/content"), HttpStatusCode.NotFound); await Problem(await Upload(outsider, path, "x.png", Png), HttpStatusCode.NotFound);
        var second = (await Body(await Upload(owner, path, "bad.pdf", "%PDF-1.7 test"u8.ToArray()))).GetProperty("items")[1].GetProperty("id").GetString(); Assert.Equal(1, (await Sweep("stream: Eicar-Test-Signature FOUND\0")).Rejected);
        await Problem(await owner.GetAsync(path + "/" + second + "/content"), HttpStatusCode.NotFound);
        // Deleting hides the file at once, but bytes wait for the retention period and for legal hold to end.
        Assert.Equal(HttpStatusCode.NoContent, (await host.MemberWriteAsync(owner, HttpMethod.Delete, path + "/" + id, new { expectedVersion = "2" })).StatusCode);
        await Problem(await owner.GetAsync(path + "/" + id + "/content"), HttpStatusCode.NotFound); host.Clock.Now += TimeSpan.FromDays(31); Assert.Equal(0, (await Sweep("stream: OK\0")).Purged);
        await using (var db = fixture.CreateContext()) await db.Workspaces.Where(w => w.Id == c.A.Id).ExecuteUpdateAsync(s => s.SetProperty(w => w.LegalHold, false));
        Assert.Equal(1, (await Sweep("stream: OK\0")).Purged); Assert.Single(Directory.GetFiles(files, "*", SearchOption.AllDirectories)); Directory.Delete(files, true);
    }
    [Theory]
    [InlineData("page.html", "<script>")]
    [InlineData("image.svg", "<svg/>")]
    [InlineData("fake.png", "not a png")]
    [InlineData("program.exe", "MZ")]
    [InlineData("binary.txt", "a\0b")]
    public void UnsafeOrMislabelledFilesAreRejected(string name, string content) => Assert.Throws<TaskValidationException>(() => FileRules.Check(FileRules.Name(name), Encoding.UTF8.GetBytes(content)));

    [MySqlFact]
    public async Task PlanLimitsGraceAndReadOnlyAreEnforcedInsideTheWriteAndNeverBlockSafetyActions()
    {
        var (host, c, _) = await PlatformHost(); await using var _h = host; using var owner = await host.LoginAsync(0); using var admin = await host.LoginAsync(2); using var guest = await host.LoginAsync(0);
        Assert.Equal("Pilot", (await Body(await owner.GetAsync(W(c.A) + "/plan"))).GetProperty("plan").GetString()); await Problem(await guest.GetAsync(W(c.B) + "/plan"), HttpStatusCode.Forbidden);
        async Task<object> Operate(Func<CompanyOperations, Task<object>> run) { await using var scope = host.Services.CreateAsyncScope(); return await run(scope.ServiceProvider.GetRequiredService<CompanyOperations>()); }
        var request = new OperatorRequest(c.A.Id, "Support Tester", "Automated plan test");
        await Operate(o => o.SetPlanAsync(request, "Team", PlanState.Grace, 5)); var plan = await Body(await admin.GetAsync(W(c.A) + "/plan"));
        Assert.Equal(("Team", false, 100), (plan.GetProperty("plan").GetString(), plan.GetProperty("readOnly").GetBoolean(), plan.GetProperty("limits").GetProperty("members").GetInt32()));
        Assert.Equal("Automated plan test", plan.GetProperty("operatorActions")[0].GetProperty("reason").GetString()); // the customer can see operator activity
        Task<HttpResponseMessage> AddLabel(string name) => host.MemberWriteAsync(owner, HttpMethod.Post, Project(c) + "/labels", new { name, color = "blue" });
        await Body(await AddLabel("In grace")); await Operate(o => o.SetPlanAsync(request, "Team", PlanState.ReadOnly));
        Assert.Equal("company.read_only", (await Problem(await AddLabel("Blocked"), HttpStatusCode.Conflict)).GetProperty("code").GetString());
        await using (var db = fixture.CreateContext()) Assert.Equal(1, await db.TaskLabels.CountAsync(l => l.ProjectId == c.A1.Id)); // the whole write rolled back
        await Body(await owner.GetAsync(Project(c))); // reading still works
        using var export = await host.MemberWriteAsync(owner, HttpMethod.Post, W(c.A) + "/export", new { password = TestPassword }); Assert.Equal(HttpStatusCode.OK, export.StatusCode); var data = JsonDocument.Parse(await export.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("taskflow.company-export.v1", data.GetProperty("format").GetString()); Assert.Contains(data.GetProperty("tasks").EnumerateArray(), t => t.GetProperty("id").GetString() == c.TaskA.Id.ToString());
        Assert.DoesNotContain("@example.test", data.ToString()); Assert.DoesNotContain(c.TaskB.Title, data.GetProperty("tasks").ToString());
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, W(c.A) + "/export", new { password = "wrong" }), HttpStatusCode.Forbidden); await Problem(await host.MemberWriteAsync(admin, HttpMethod.Post, W(c.A) + "/export", new { password = TestPassword }), HttpStatusCode.Forbidden);
        var diagnostics = JsonSerializer.Serialize(await Operate(o => o.DiagnosticsAsync(request))); Assert.DoesNotContain(c.TaskA.Title, diagnostics); Assert.DoesNotContain("@", diagnostics);
        await Assert.ThrowsAsync<ArgumentException>(() => Operate(o => o.DiagnosticsAsync(request with { Reason = "" })));
    }
    [MySqlFact]
    public async Task ClosureNeedsProofWaitsThirtyDaysAndPurgesOnlyThatCompany()
    {
        var (host, c, files) = await PlatformHost(); await using var _ = host; using var owner = await host.LoginAsync(0); var path = W(c.A) + "/closure"; var request = new OperatorRequest(c.A.Id, "Support Tester", "Customer asked to close");
        async Task<JsonElement> Purge(bool confirm) { await using var scope = host.Services.CreateAsyncScope(); return JsonSerializer.SerializeToElement(await scope.ServiceProvider.GetRequiredService<CompanyOperations>().PurgeAsync(request, confirm)); }
        object Close(string name) => new { companyName = name, password = TestPassword };
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, path, Close(c.A.Name)), HttpStatusCode.BadRequest); Assert.Equal("legal_hold", (await Purge(true)).GetProperty("blocked").GetString());
        await using (var db = fixture.CreateContext()) await db.Workspaces.Where(w => w.Id == c.A.Id).ExecuteUpdateAsync(s => s.SetProperty(w => w.LegalHold, false));
        Assert.Equal("closure_not_requested", (await Purge(true)).GetProperty("blocked").GetString()); await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, path, Close("Wrong")), HttpStatusCode.BadRequest);
        await Body(await Upload(owner, TaskPath(c, c.TaskA.Id) + "/attachments", "a.png", Png));
        Assert.Equal(HttpStatusCode.NoContent, (await host.MemberWriteAsync(owner, HttpMethod.Post, path, Close(c.A.Name))).StatusCode);
        Assert.Equal("company.read_only", (await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, Project(c) + "/labels", new { name = "Late", color = "blue" }), HttpStatusCode.Conflict)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await host.MemberWriteAsync(owner, HttpMethod.Delete, path, new { password = TestPassword })).StatusCode); await Body(await host.MemberWriteAsync(owner, HttpMethod.Post, Project(c) + "/labels", new { name = "Reopened", color = "blue" }));
        Assert.Equal(HttpStatusCode.NoContent, (await host.MemberWriteAsync(owner, HttpMethod.Post, path, Close(c.A.Name))).StatusCode); Assert.Equal("waiting_period", (await Purge(true)).GetProperty("blocked").GetString());
        host.Clock.Now += TimeSpan.FromDays(31); var dry = await Purge(false); Assert.Equal(JsonValueKind.Null, dry.GetProperty("blocked").ValueKind); Assert.True(dry.GetProperty("rows").GetProperty("Tasks").GetInt64() > 0);
        int before; await using (var db = fixture.CreateContext()) before = await db.Tasks.IgnoreQueryFilters().CountAsync(t => t.WorkspaceId == c.B.Id);
        Assert.Equal("operator.purge_completed", (await Purge(true)).GetProperty("code").GetString()); Assert.Empty(Directory.GetFiles(files, "*", SearchOption.AllDirectories)); Directory.Delete(files, true);
        await using var check = fixture.CreateContext(); Assert.False(await check.Workspaces.AnyAsync(w => w.Id == c.A.Id)); Assert.Equal(before, await check.Tasks.IgnoreQueryFilters().CountAsync(t => t.WorkspaceId == c.B.Id));
        Assert.True(await check.OperatorActions.AnyAsync(o => o.WorkspaceId == c.A.Id && o.Action == "PurgeCompleted")); await check.OperatorActions.Where(o => o.WorkspaceId == c.A.Id).ExecuteDeleteAsync();
    }
    [MySqlFact]
    public async Task PurgeListCoversEveryCompanyTable()
    {
        await using var db = fixture.CreateContext(); var tables = await db.Database.SqlQueryRaw<string>("SELECT DISTINCT TABLE_NAME AS `Value` FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND COLUMN_NAME = 'WorkspaceId'").ToListAsync();
        // Operator actions are deliberately kept as the record of the purge. Security events hold account history, not company content.
        Assert.Equal(tables.Select(t => t.ToLowerInvariant()).Where(t => t is not ("operatoractions" or "securityevents")).Order(), CompanyOperations.PurgeOrder.Select(t => t.ToLowerInvariant()).Order());
    }
    [MySqlFact]
    public async Task ApiKeysAreScopedRevocableAndCannotReachGovernanceOrOtherCompanies()
    {
        var (host, c, _) = await PlatformHost(); await using var _h = host; using var owner = await host.LoginAsync(0); var path = W(c.A) + "/api-keys";
        async Task<(string Id, string Secret)> Create(string scope) { var made = await Body(await host.MemberWriteAsync(owner, HttpMethod.Post, path, new { name = scope + " key", scope, expiresInDays = 30, password = TestPassword })); return (made.GetProperty("key").GetProperty("id").GetString()!, made.GetProperty("secret").GetString()!); }
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, path, new { name = "x", scope = "Read", expiresInDays = 30, password = "wrong" }), HttpStatusCode.Forbidden);
        var read = await Create("Read"); var write = await Create("Write");
        HttpClient Client(string secret) { var client = host.Client(); client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret); return client; }
        using var reader = Client(read.Secret); using var writer = Client(write.Secret); using var forged = Client("tfk_" + new string('0', 64));
        await Body(await reader.GetAsync(Project(c) + "/tasks")); Assert.Equal(HttpStatusCode.Unauthorized, (await forged.GetAsync(Project(c))).StatusCode);
        var label = new { name = "From a key", color = "teal" };
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(Project(c) + "/labels", label)).StatusCode); Assert.Equal(HttpStatusCode.OK, (await writer.PostAsJsonAsync(Project(c) + "/labels", label)).StatusCode); // no CSRF token needed
        // The creator also belongs to company B, but this key does not.
        Assert.Equal(HttpStatusCode.NotFound, (await writer.GetAsync(W(c.B) + "/projects")).StatusCode);
        foreach (var blocked in new[] { path, W(c.A) + "/plan", W(c.A) + "/members", W(c.A) + "/policy", "/api/v1/auth/me", "/api/v1/projects" }) Assert.Equal(HttpStatusCode.Forbidden, (await writer.GetAsync(blocked)).StatusCode);
        var listed = (await Body(await owner.GetAsync(path))).ToString(); Assert.DoesNotContain(read.Secret, listed); Assert.DoesNotContain("secretHash", listed, StringComparison.OrdinalIgnoreCase);
        await using (var db = fixture.CreateContext()) Assert.DoesNotContain(read.Secret[4..], JsonSerializer.Serialize(await db.ApiKeys.Where(k => k.WorkspaceId == c.A.Id).ToArrayAsync()));
        Assert.Equal(HttpStatusCode.NoContent, (await host.MemberWriteAsync(owner, HttpMethod.Delete, path + "/" + read.Id, new { })).StatusCode); Assert.Equal(HttpStatusCode.Unauthorized, (await reader.GetAsync(Project(c))).StatusCode);
        host.Clock.Now += TimeSpan.FromDays(31); Assert.Equal(HttpStatusCode.Unauthorized, (await writer.GetAsync(Project(c))).StatusCode);
    }
    private sealed class RecordingTransport : IWebhookTransport
    {
        public int Status = 200; public List<(string Body, string Signature, string EventId)> Sent = [];
        public Task<int> PostAsync(Uri url, string body, string signature, string eventId, CancellationToken token) { lock (Sent) Sent.Add((body, signature, eventId)); return Task.FromResult(Status); }
    }
    [MySqlFact]
    public async Task WebhooksAreSignedMetadataOnlyRetriedAndRespectTheCreatorsProjectAccess()
    {
        var (host, c, _) = await PlatformHost(); await using var _h = host; using var owner = await host.LoginAsync(0); using var admin = await host.LoginAsync(2); var path = W(c.A) + "/webhooks"; var transport = new RecordingTransport();
        foreach (var bad in new[] { "http://example.com/x", "https://localhost/x", "https://127.0.0.1/x", "https://[::1]/x", "https://example.com:8443/x", "https://u:p@example.com/", "https://db.internal/x" }) await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, path, new { url = bad, password = TestPassword }), HttpStatusCode.BadRequest);
        host.Clock.Now += TimeSpan.FromMinutes(2); var made = await Body(await host.MemberWriteAsync(owner, HttpMethod.Post, path, new { url = "https://hooks.example.com/taskflow", password = TestPassword })); var secret = made.GetProperty("secret").GetString()!;
        // The admin has no grant on A1, so their webhook must learn nothing about it.
        await Body(await host.MemberWriteAsync(admin, HttpMethod.Post, path, new { url = "https://admin.example.com/", password = TestPassword }));
        await Body(await host.MemberWriteAsync(owner, HttpMethod.Post, Project(c) + "/labels", new { name = "PRIVATE_LABEL", color = "blue" }));
        await using (var db = fixture.CreateContext()) await db.WebhookDeliveries.Where(d => d.WorkspaceId == c.A.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.AvailableAtUtc, host.Clock.Now.UtcDateTime));
        async Task Pump() { await using var scope = host.Services.CreateAsyncScope(); await ActivatorUtilities.CreateInstance<WebhookPump>(scope.ServiceProvider, transport).RunAsync(); }
        transport.Status = 500; await Pump(); Assert.Single(transport.Sent); transport.Status = 204; await Pump(); Assert.Single(transport.Sent); // not due yet
        host.Clock.Now += TimeSpan.FromSeconds(31); await Task.WhenAll(Pump(), Pump()); Assert.Equal(2, transport.Sent.Count); // two replicas, one delivery
        var sent = transport.Sent[1]; Assert.DoesNotContain("PRIVATE_LABEL", sent.Body); Assert.Equal("Project.ProjectPlanChanged", JsonDocument.Parse(sent.Body).RootElement.GetProperty("type").GetString()); Assert.Equal(transport.Sent[0].EventId, sent.EventId);
        Assert.Equal(WebhookPolicy.Sign(secret, long.Parse(sent.Signature[2..sent.Signature.IndexOf(',')]), sent.Body), sent.Signature);
        await using var check = fixture.CreateContext(); Assert.Equal(new[] { "Skipped", "Succeeded" }, (await check.WebhookDeliveries.Where(d => d.WorkspaceId == c.A.Id).Select(d => d.State).ToArrayAsync()).Select(s => s.ToString()).Order());
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(await check.Webhooks.Where(w => w.WorkspaceId == c.A.Id).ToArrayAsync()));
    }
    [Theory]
    [InlineData("10.0.0.1", false)] [InlineData("127.0.0.1", false)] [InlineData("169.254.169.254", false)] [InlineData("172.20.1.1", false)] [InlineData("192.168.1.1", false)] [InlineData("100.64.0.1", false)] [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)] [InlineData("fd00::1", false)] [InlineData("fe80::1", false)] [InlineData("::ffff:10.0.0.1", false)] [InlineData("2002:0a00:0001::1", false)] [InlineData("64:ff9b::a00:1", false)] [InlineData("8.8.8.8", true)] [InlineData("2606:4700::1111", true)]
    public void WebhookDestinationsMustBePublic(string address, bool expected) => Assert.Equal(expected, WebhookPolicy.IsPublic(IPAddress.Parse(address)));
    [Fact]
    public async Task WebhookClientRefusesNamesThatResolveToThisMachine()
    {
        using var client = WebhookPolicy.CreateClient(); var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://localhost/")); Assert.Contains("not public", error.ToString());
    }
}
