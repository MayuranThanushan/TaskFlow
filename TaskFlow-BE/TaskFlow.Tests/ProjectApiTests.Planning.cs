using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Planning;
using TaskFlow.Tests.Fixtures;
namespace TaskFlow.Tests;
public sealed partial class ProjectApiTests
{
    private async Task<(ProjectHost Host, Companies Companies)> PlanningHost()
    {
        var host = new ProjectHost(fixture, true, true, true) { Settings = { ["Planning:Enabled"] = "true" } };
        await host.InitializeAsync(); return (host, await SeedCompanies(host));
    }
    private async Task<TaskItem> AddTask(Project project, string title, TaskState status = TaskState.ToDo)
    {
        await using var db = fixture.CreateContext(); var rank = await db.Tasks.IgnoreQueryFilters().Where(t => t.ProjectId == project.Id).MaxAsync(t => (long?)t.BoardRank) ?? 0;
        var task = new TaskItem { WorkspaceId = project.WorkspaceId, ProjectId = project.Id, Title = title, Status = status, BoardRank = rank + 1024 };
        db.Tasks.Add(task); await db.SaveChangesAsync(); return task;
    }
    private static string Project(Companies c) => W(c.A) + "/projects/" + c.A1.Id;
    private static string TaskPath(Companies c, long id) => W(c.A) + "/tasks/" + id;

    [MySqlFact]
    public async Task PlanningIsHiddenWhenDisabledAndFromEveryOutsiderBeforeValidation()
    {
        await using (var off = new ProjectHost(fixture, true, true, true)) { await off.InitializeAsync(); var x = await SeedCompanies(off); using var user = await off.LoginAsync(0); Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync(Project(x) + "/planning")).StatusCode); }
        var (host, c) = await PlanningHost(); await using var _ = host; using var outsider = await host.LoginAsync(1); using var admin = await host.LoginAsync(2); using var owner = await host.LoginAsync(0);
        await Problem(await outsider.GetAsync(Project(c) + "/calendar?fromUtc=bad"), HttpStatusCode.NotFound);
        await Problem(await host.MemberWriteAsync(outsider, HttpMethod.Post, TaskPath(c, c.TaskA.Id) + "/links", new { kind = "nonsense" }), HttpStatusCode.NotFound);
        // A company admin without a project grant has no implicit access to private planning data.
        await Problem(await admin.GetAsync(Project(c) + "/planning"), HttpStatusCode.NotFound);
        // The guest can read their project but never change its plan.
        var guest = W(c.B) + "/projects/" + c.B1.Id; Assert.False((await Body(await owner.GetAsync(guest + "/planning"))).GetProperty("canWrite").GetBoolean());
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, guest + "/labels", new { name = "No", color = "blue" }), HttpStatusCode.Forbidden);
        // A project addressed through the wrong company is indistinguishable from a missing one.
        await Problem(await owner.GetAsync(W(c.B) + "/projects/" + c.A1.Id + "/planning"), HttpStatusCode.NotFound);
    }
    [MySqlFact]
    public async Task LabelsMilestonesAndWipHaveRevisionsLimitsScopeAndTaskFiltering()
    {
        var (host, c) = await PlanningHost(); await using var _ = host; using var owner = await host.LoginAsync(0); var path = Project(c); var task = TaskPath(c, c.TaskA.Id); var second = await AddTask(c.A1, "Unlabelled");
        var plan = await Body(await host.MemberWriteAsync(owner, HttpMethod.Post, path + "/labels", new { name = " Launch ", color = "violet" })); var label = plan.GetProperty("labels")[0]; var id = label.GetProperty("id").GetString()!;
        Assert.Equal("Launch", label.GetProperty("name").GetString());
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, path + "/labels", new { name = "launch", color = "blue" }), HttpStatusCode.BadRequest);
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Post, path + "/labels", new { name = "Other", color = "url(x)" }), HttpStatusCode.BadRequest);
        Assert.Equal(id, (await Body(await host.MemberWriteAsync(owner, HttpMethod.Put, task + "/labels", new { labelIds = new[] { id } }))).GetProperty("labels")[0].GetProperty("id").GetString());
        var filtered = await Body(await owner.GetAsync(path + "/tasks?labelId=" + id)); Assert.Equal(c.TaskA.Id.ToString(), Assert.Single(filtered.GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        // Labels belong to one project; a sibling project's task cannot use them.
        var other = await AddTask(c.A2, "Sibling"); await Problem(await host.MemberWriteAsync(owner, HttpMethod.Put, TaskPath(c, other.Id) + "/labels", new { labelIds = new[] { id } }), HttpStatusCode.BadRequest);
        await Body(await host.MemberWriteAsync(owner, HttpMethod.Put, path + "/labels/" + id, new { name = "Launch day", color = "red", expectedVersion = "1" }));
        Assert.Equal("resource.conflict", (await Problem(await host.MemberWriteAsync(owner, HttpMethod.Delete, path + "/labels/" + id, new { expectedVersion = "1" }), HttpStatusCode.Conflict)).GetProperty("code").GetString());
        plan = await Body(await host.MemberWriteAsync(owner, HttpMethod.Delete, path + "/labels/" + id, new { expectedVersion = "2" })); Assert.Empty(plan.GetProperty("labels").EnumerateArray());

        plan = await Body(await host.MemberWriteAsync(owner, HttpMethod.Post, path + "/milestones", new { name = "Beta", dueDate = "2027-02-14" })); var milestone = plan.GetProperty("milestones")[0].GetProperty("id").GetString();
        foreach (var t in new[] { c.TaskA.Id, second.Id }) await Body(await host.MemberWriteAsync(owner, HttpMethod.Put, TaskPath(c, t) + "/milestone", new { milestoneId = milestone }));
        await using (var db = fixture.CreateContext()) await db.Tasks.IgnoreQueryFilters().Where(t => t.Id == second.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TaskState.Done));
        var beta = (await Body(await owner.GetAsync(path + "/planning"))).GetProperty("milestones")[0]; Assert.Equal(2, beta.GetProperty("totalTasks").GetInt32()); Assert.Equal(1, beta.GetProperty("completedTasks").GetInt32()); Assert.Equal("2027-02-14", beta.GetProperty("dueDate").GetString());
        plan = await Body(await host.MemberWriteAsync(owner, HttpMethod.Put, path + "/milestones/" + milestone, new { name = "Beta", dueDate = "2027-02-14", completed = true, expectedVersion = "1" })); Assert.NotEqual(JsonValueKind.Null, plan.GetProperty("milestones")[0].GetProperty("completedAtUtc").ValueKind);

        Assert.Equal(3, (await Body(await host.MemberWriteAsync(owner, HttpMethod.Put, path + "/planning/wip", new { wipLimit = 3, expectedVersion = "0" }))).GetProperty("wipLimit").GetInt32());
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Put, path + "/planning/wip", new { wipLimit = 4, expectedVersion = "0" }), HttpStatusCode.Conflict);
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Put, path + "/planning/wip", new { wipLimit = 0, expectedVersion = "1" }), HttpStatusCode.BadRequest);
        // Planning never edits the task itself, so board revisions are untouched and no private text reaches history.
        await using var check = fixture.CreateContext(); Assert.Equal(c.TaskA.Version, (await check.Tasks.SingleAsync(t => t.Id == c.TaskA.Id)).Version);
        Assert.All(await check.OutboxEvents.Where(e => e.WorkspaceId == c.A.Id).ToArrayAsync(), e => Assert.DoesNotContain("Launch", JsonSerializer.Serialize(e)));
    }
    [MySqlFact]
    public async Task ChecklistAndLinksRejectCyclesForeignTasksAndStaleEdits()
    {
        var (host, c) = await PlanningHost(); await using var _ = host; using var owner = await host.LoginAsync(0); var a = c.TaskA; var b = await AddTask(c.A1, "B", TaskState.Done); var d = await AddTask(c.A1, "D"); var elsewhere = await AddTask(c.A2, "Elsewhere");
        Task<HttpResponseMessage> Link(long from, string kind, long to) => host.MemberWriteAsync(owner, HttpMethod.Post, TaskPath(c, from) + "/links", new { kind, targetTaskId = to.ToString() });
        foreach (var bad in new[] { a.Id, elsewhere.Id, c.TaskB.Id, c.DeletedB.Id, long.MaxValue }) await Problem(await Link(a.Id, "Subtask", bad), HttpStatusCode.BadRequest);
        await Body(await Link(a.Id, "Subtask", b.Id)); await Body(await Link(b.Id, "Subtask", d.Id));
        await Problem(await Link(d.Id, "Subtask", a.Id), HttpStatusCode.BadRequest); // three-step cycle
        await Problem(await Link(a.Id, "Subtask", d.Id), HttpStatusCode.BadRequest); // one parent only
        await Body(await Link(a.Id, "BlockedBy", d.Id)); await Problem(await Link(d.Id, "BlockedBy", a.Id), HttpStatusCode.BadRequest);
        await Body(await Link(d.Id, "Related", a.Id)); var plan = await Body(await Link(a.Id, "Related", d.Id)); // symmetric: one row
        Assert.Single(plan.GetProperty("related").EnumerateArray()); Assert.Single(plan.GetProperty("blockedBy").EnumerateArray()); Assert.Single(plan.GetProperty("subtasks").EnumerateArray());
        var summary = (await Body(await owner.GetAsync(Project(c) + "/planning/tasks"))).GetProperty("items").EnumerateArray().Single(t => t.GetProperty("taskId").GetString() == a.Id.ToString());
        Assert.Equal((1, 1, 1), (summary.GetProperty("subtasksDone").GetInt32(), summary.GetProperty("subtasksTotal").GetInt32(), summary.GetProperty("openBlockers").GetInt32()));
        // Subtasks are ordinary tasks, so the project total counts each once.
        Assert.Equal(3, (await Body(await owner.GetAsync(Project(c)))).GetProperty("totalTasks").GetInt32());
        await using (var db = fixture.CreateContext()) await db.Tasks.IgnoreQueryFilters().Where(t => t.Id == d.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.DeletedAtUtc, DateTime.UtcNow));
        Assert.Empty((await Body(await owner.GetAsync(TaskPath(c, a.Id) + "/plan"))).GetProperty("blockedBy").EnumerateArray());

        var path = TaskPath(c, a.Id) + "/checklist"; var item = (await Body(await host.MemberWriteAsync(owner, HttpMethod.Post, path, new { text = "PRIVATE_CHECK" }))).GetProperty("checklist")[0]; var id = item.GetProperty("id").GetString();
        var racing = await Task.WhenAll(Enumerable.Range(0, 2).Select(i => host.MemberWriteAsync(owner, HttpMethod.Put, path + "/" + id, new { text = "Edit " + i, isDone = true, expectedVersion = "1" })));
        Assert.Single(racing, r => r.IsSuccessStatusCode); Assert.Single(racing, r => r.StatusCode == HttpStatusCode.Conflict);
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Put, TaskPath(c, b.Id) + "/checklist/" + id, new { text = "Wrong task", isDone = false, expectedVersion = "2" }), HttpStatusCode.NotFound);
        Assert.Empty((await Body(await host.MemberWriteAsync(owner, HttpMethod.Delete, path + "/" + id, new { expectedVersion = "2" }))).GetProperty("checklist").EnumerateArray());
        await using var check = fixture.CreateContext(); Assert.DoesNotContain("PRIVATE_CHECK", JsonSerializer.Serialize(await check.OutboxEvents.Where(e => e.WorkspaceId == c.A.Id).ToArrayAsync()));
    }
    [MySqlFact]
    public async Task PlanningDatabaseRejectsCrossCompanyParents()
    {
        var (host, c) = await PlanningHost(); await using var _ = host;
        await using var db = fixture.CreateContext(); db.ChecklistItems.Add(new() { WorkspaceId = c.A.Id, ProjectId = c.A1.Id, TaskId = c.TaskB.Id, Text = "Foreign" }); await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        await using var two = fixture.CreateContext(); two.TaskLinks.Add(new() { WorkspaceId = c.A.Id, ProjectId = c.A1.Id, SourceTaskId = c.TaskA.Id, TargetTaskId = c.TaskB.Id, Kind = TaskLinkKind.Related }); await Assert.ThrowsAsync<DbUpdateException>(() => two.SaveChangesAsync());
    }
    [MySqlFact]
    public async Task CalendarReturnsOnlyBoundedScopedWork()
    {
        var (host, c) = await PlanningHost(); await using var _ = host; using var owner = await host.LoginAsync(0); var inside = await AddTask(c.A1, "Inside"); var edge = await AddTask(c.A1, "Edge");
        await using (var db = fixture.CreateContext()) { await db.Tasks.IgnoreQueryFilters().Where(t => t.Id == inside.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.DueDateUtc, new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc))); await db.Tasks.IgnoreQueryFilters().Where(t => t.Id == edge.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.DueDateUtc, new DateTime(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc))); }
        var month = await Body(await owner.GetAsync(Project(c) + "/calendar?fromUtc=2027-03-01T00:00:00Z&toUtc=2027-04-01T00:00:00Z"));
        Assert.Equal("Inside", Assert.Single(month.GetProperty("tasks").EnumerateArray()).GetProperty("title").GetString());
        foreach (var query in new[] { "?fromUtc=2027-03-01T00:00:00Z&toUtc=2027-06-01T00:00:00Z", "?fromUtc=2027-03-01&toUtc=2027-03-02", "?fromUtc=2027-03-02T00:00:00Z&toUtc=2027-03-01T00:00:00Z" })
            await Problem(await owner.GetAsync(Project(c) + "/calendar" + query), HttpStatusCode.BadRequest);
    }
    [Theory]
    [InlineData(RecurrenceFrequency.Monthly, 1, "2027-02-28")]
    [InlineData(RecurrenceFrequency.Monthly, 2, "2027-03-31")]
    [InlineData(RecurrenceFrequency.Weekly, 1, "2027-02-07")]
    [InlineData(RecurrenceFrequency.Daily, 1, "2027-02-01")]
    public void RecurrenceIsComputedFromTheAnchor(RecurrenceFrequency frequency, int occurrence, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), Recurrence.DateOf(new() { Frequency = frequency, AnchorDate = new(2027, 1, 31) }, occurrence));
    [Fact]
    public void RecurrenceKeepsWallClockAcrossDaylightSaving()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        Assert.Equal(new DateTime(2027, 3, 13, 14, 0, 0), Recurrence.DueUtc(new(2027, 3, 13), new(9, 0), zone)); Assert.Equal(new DateTime(2027, 3, 15, 13, 0, 0), Recurrence.DueUtc(new(2027, 3, 15), new(9, 0), zone));
        Assert.Equal(new DateTime(2027, 3, 14, 7, 0, 0), Recurrence.DueUtc(new(2027, 3, 14), new(2, 30), zone)); // skipped hour moves to 03:00
        Assert.Equal(new DateTime(2027, 11, 7, 5, 30, 0), Recurrence.DueUtc(new(2027, 11, 7), new(1, 30), zone)); // first of the repeated hour
    }
    [MySqlFact]
    public async Task RecurringTasksAreCreatedOnceSkipMissedDatesAndPauseWhenAuthorityEnds()
    {
        var (host, c) = await PlanningHost(); await using var _ = host; using var owner = await host.LoginAsync(0); var path = TaskPath(c, c.TaskA.Id); var now = host.Clock.GetUtcNow();
        await Body(await host.MemberWriteAsync(owner, HttpMethod.Post, path + "/checklist", new { text = "Copy me" }));
        var anchor = DateOnly.FromDateTime(now.UtcDateTime);
        object Rule(string version, string zone = "UTC") => new { frequency = "Daily", interval = 1, timeZone = zone, anchorDate = anchor.ToString("yyyy-MM-dd"), localTime = "23:59", expectedVersion = version };
        await Problem(await host.MemberWriteAsync(owner, HttpMethod.Put, path + "/recurrence", Rule("0", "Mars/Base")), HttpStatusCode.BadRequest);
        Assert.Equal("Daily", (await Body(await host.MemberWriteAsync(owner, HttpMethod.Put, path + "/recurrence", Rule("0")))).GetProperty("recurrence").GetProperty("frequency").GetString());
        async Task<RecurrenceResult> Run() { await using var scope = host.Services.CreateAsyncScope(); return await scope.ServiceProvider.GetRequiredService<RecurrenceGenerator>().RunAsync(); }
        async Task<int> Copies() { await using var db = fixture.CreateContext(); return await db.RecurrenceInstances.CountAsync(i => i.WorkspaceId == c.A.Id); }
        host.Clock.Now += TimeSpan.FromDays(1); await Task.WhenAll(Run(), Run()); // two replicas, one occurrence
        var first = await Copies(); Assert.Equal(1, first);
        host.Clock.Now += TimeSpan.FromDays(10); await Run(); Assert.Equal(2, await Copies()); // ten missed days do not flood the board
        await using (var db = fixture.CreateContext())
        {
            var copy = await db.RecurrenceInstances.Where(i => i.WorkspaceId == c.A.Id).OrderBy(i => i.OccurrenceDate).Select(i => i.TaskId).FirstAsync(); Assert.Equal("Copy me", (await db.ChecklistItems.SingleAsync(i => i.TaskId == copy)).Text); Assert.Equal(c.TaskA.Title, (await db.Tasks.SingleAsync(t => t.Id == copy)).Title);
            using var later = await host.LoginAsync(0); // eleven days on, the first session has expired
            await Problem(await host.MemberWriteAsync(later, HttpMethod.Put, TaskPath(c, copy) + "/recurrence", Rule("0")), HttpStatusCode.BadRequest);
            await db.Tasks.IgnoreQueryFilters().Where(t => t.Id == c.TaskA.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.DeletedAtUtc, DateTime.UtcNow));
        }
        host.Clock.Now += TimeSpan.FromDays(2); Assert.Equal(1, (await Run()).Paused); Assert.Equal(2, await Copies());
    }
}
