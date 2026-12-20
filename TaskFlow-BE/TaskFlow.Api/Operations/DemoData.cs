using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Identity;
using TaskFlow.Infrastructure.Persistence;
namespace TaskFlow.Api.Operations;

// Fictional people and work for local evaluation. Addresses use the reserved example.test domain.
public static class DemoData
{
    public const string Company = "Northwind Studio", Owner = "maya@example.test";
    private static readonly (string Email, string Name, WorkspaceRole Role)[] People =
    [
        (Owner, "Maya Fernando", WorkspaceRole.Owner), ("daniel@example.test", "Daniel Okafor", WorkspaceRole.Admin), ("sofia@example.test", "Sofia Marin", WorkspaceRole.Member),
        ("liam@example.test", "Liam Novak", WorkspaceRole.Member), ("aisha@example.test", "Aisha Rahman", WorkspaceRole.Member), ("noah@example.test", "Noah Kim", WorkspaceRole.Guest)
    ];
    // Title, status, priority, assignee index (-1 none), due in days (null none), label indexes, milestone index (-1 none)
    private sealed record T(string Title, TaskState Status, TaskPriority Priority, int Who, int? Due, int[] Labels, int Milestone);
    public static async Task<object> CreateAsync(TaskFlowDbContext db, UserManager<ApplicationUser> users, string password, TimeProvider clock)
    {
        if (password.Length < 12) throw new ArgumentException("Set TASKFLOW_DEMO_PASSWORD to a password of at least 12 characters with upper, lower, digit and symbol.");
        if (await db.Users.AnyAsync(u => u.Email == Owner)) throw new ArgumentException("Demo data already exists in this database.");
        var now = clock.GetUtcNow().UtcDateTime; var today = DateOnly.FromDateTime(now);
        await using var transaction = await db.Database.BeginTransactionAsync(); var people = new List<ApplicationUser>();
        foreach (var person in People)
        {
            var user = new ApplicationUser { DisplayName = person.Name, UserName = person.Email, Email = person.Email, EmailConfirmed = true };
            if (!(await users.CreateAsync(user, password)).Succeeded) throw new ArgumentException("The demo password does not meet the account password rules."); people.Add(user);
        }
        var company = new Workspace { Name = Company }; db.Workspaces.Add(company); await db.SaveChangesAsync();
        for (var i = 0; i < People.Length; i++) db.WorkspaceMemberships.Add(new() { WorkspaceId = company.Id, UserId = people[i].Id, Role = People[i].Role, State = WorkspaceMembershipState.Active });
        await db.SaveChangesAsync();

        async Task Project(string name, string description, int owner, int[] members, (string, string)[] labelSet, (string, int, bool)[] milestoneSet, int? wip, T[] work)
        {
            var project = new Project { WorkspaceId = company.Id, OwnerId = people[owner].Id, Name = name, Description = description }; db.Projects.Add(project); await db.SaveChangesAsync();
            foreach (var m in members) db.ProjectMembers.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, UserId = people[m].Id, Role = People[m].Role == WorkspaceRole.Guest ? MembershipRole.Viewer : MembershipRole.Member });
            var labels = labelSet.Select(l => new TaskLabel { WorkspaceId = company.Id, ProjectId = project.Id, Name = l.Item1, Color = l.Item2 }).ToArray(); db.TaskLabels.AddRange(labels);
            var milestones = milestoneSet.Select(m => new Milestone { WorkspaceId = company.Id, ProjectId = project.Id, Name = m.Item1, DueDate = today.AddDays(m.Item2), CompletedAtUtc = m.Item3 ? now.AddDays(m.Item2) : null }).ToArray(); db.Milestones.AddRange(milestones);
            if (wip is not null) db.ProjectPlanSettings.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, WipLimit = wip });
            db.ActivityLogs.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, ActorUserId = people[owner].Id, ActionType = ActivityAction.ProjectCreated }); await db.SaveChangesAsync();
            var rank = 0L; var tasks = work.Select(t => new TaskItem { WorkspaceId = company.Id, ProjectId = project.Id, Title = t.Title, Status = t.Status, Priority = t.Priority, AssigneeId = t.Who < 0 ? null : people[t.Who].Id, DueDateUtc = t.Due is { } d ? now.Date.AddDays(d).AddHours(11.5) : null, BoardRank = rank += 1024 }).ToArray();
            foreach (var task in tasks) { db.Tasks.Add(task); await db.SaveChangesAsync(); } // one at a time keeps IDs in story order
            for (var i = 0; i < work.Length; i++)
            {
                foreach (var l in work[i].Labels) db.TaskLabelLinks.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, TaskId = tasks[i].Id, LabelId = labels[l].Id });
                if (work[i].Milestone >= 0) db.TaskMilestones.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, TaskId = tasks[i].Id, MilestoneId = milestones[work[i].Milestone].Id });
                var actor = people[Math.Max(0, work[i].Who)].Id; db.ActivityLogs.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, TaskId = tasks[i].Id, ActorUserId = people[owner].Id, ActionType = ActivityAction.TaskCreated });
                if (work[i].Status != TaskState.ToDo && People[Math.Max(0, work[i].Who)].Role != WorkspaceRole.Guest) db.ActivityLogs.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, TaskId = tasks[i].Id, ActorUserId = actor, ActionType = ActivityAction.TaskStatusChanged });
            }
            await db.SaveChangesAsync();
            if (name != "Website relaunch") return;
            var home = tasks[1]; home.Description = "The new home page has to explain what we do in one screen.\n\nUse the approved photography, keep the call to action above the fold on a 13-inch laptop, and check both themes before review.";
            foreach (var (text, done) in new[] { ("Confirm headline with marketing", true), ("Export hero image at 2x", true), ("Check contrast in both themes", true), ("Review on a small phone", false), ("Get sign-off from Maya", false) })
                db.ChecklistItems.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, TaskId = home.Id, Text = text, IsDone = done });
            void Link(int from, int to, TaskLinkKind kind) => db.TaskLinks.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, SourceTaskId = tasks[from].Id, TargetTaskId = tasks[to].Id, Kind = kind });
            Link(1, 0, TaskLinkKind.Subtask); Link(1, 5, TaskLinkKind.Subtask); Link(1, 2, TaskLinkKind.BlockedBy); Link(8, 1, TaskLinkKind.BlockedBy); Link(1, 4, TaskLinkKind.Related);
            foreach (var (who, body, hours) in new[] { (2, "First version is up. The headline wraps badly under 360 pixels, so I shortened it.", 30), (0, "Much clearer than the old one. Can we make the second button quieter?", 22), (2, "Done. It is a text link now, so there is only one obvious action.", 4) })
                db.TaskComments.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, TaskId = home.Id, AuthorId = people[who].Id, Body = body, CreatedAtUtc = now.AddHours(-hours) });
            var weekly = tasks[10]; db.RecurrenceRules.Add(new() { WorkspaceId = company.Id, ProjectId = project.Id, TaskId = weekly.Id, CreatedByUserId = people[0].Id, Frequency = RecurrenceFrequency.Weekly, TimeZone = "Asia/Colombo", AnchorDate = today.AddDays(3), LocalTime = new(17, 0), NextDueUtc = now.Date.AddDays(10).AddHours(11.5) });
            await db.SaveChangesAsync();
        }
        const TaskState Todo = TaskState.ToDo, Doing = TaskState.InProgress, Done = TaskState.Done; const TaskPriority Low = TaskPriority.Low, Med = TaskPriority.Medium, High = TaskPriority.High;
        await Project("Website relaunch", "A faster, clearer public site with one message per page.", 0, [1, 2, 3, 4, 5], [("Design", "violet"), ("Content", "amber"), ("Frontend", "blue"), ("Accessibility", "green"), ("Launch", "red")], [("Content freeze", -2, true), ("Beta review", 6, false), ("Public launch", 20, false)], 4,
        [
            new("Choose hero photography", Done, Med, 2, -4, [0], 0), new("Build the new home page", Doing, High, 2, 2, [0, 2], 1), new("Approve brand colours for dark mode", Doing, High, 0, 1, [0, 3], 1), new("Write pricing page copy", Doing, Med, 4, 0, [1], 1),
            new("Audit keyboard navigation", Doing, High, 3, 3, [3], 1), new("Compress images to under 200 KB", Todo, Med, 3, 5, [2], 1), new("Set up redirects from the old site", Todo, High, 3, 8, [2, 4], 2), new("Draft launch announcement", Todo, Med, 4, 12, [1, 4], 2),
            new("Run beta review with five customers", Todo, High, 0, 6, [4], 1), new("Fix form labels for screen readers", Done, High, 3, -1, [3], 1), new("Weekly launch check-in", Todo, Low, 0, 3, [4], -1), new("Collect customer quotes", Done, Low, 4, -6, [1], 0),
            new("Map every page to one goal", Done, Med, 0, -9, [1], 0), new("Translate key pages to Tamil and Sinhala", Todo, Med, 4, 16, [1], 2), new("Add a cookie-free analytics view", Todo, Low, -1, null, [2], -1), new("Test on slow mobile networks", Todo, Med, 2, 9, [2, 3], 2)
        ]);
        await Project("Mobile app 2.0", "Offline-first field app for the service team.", 1, [0, 2, 3], [("iOS", "slate"), ("Android", "green"), ("Bug", "red"), ("Research", "teal")], [("Internal alpha", 14, false)], 3,
        [
            new("Interview six field technicians", Done, High, 2, -8, [3], -1), new("Sketch the offline sync flow", Doing, High, 1, 4, [3], 0), new("Crash when the camera is denied", Doing, High, 3, -1, [0, 2], 0), new("Design the job list", Todo, Med, 2, 7, [0, 1], 0),
            new("Pick a local database", Done, Med, 3, -3, [1], -1), new("Battery use above target", Todo, High, 3, 10, [1, 2], 0), new("Write the alpha test plan", Todo, Med, 0, 11, [3], 0)
        ]);
        await Project("Customer onboarding", "Get a new customer to their first finished task in one day.", 0, [1, 4], [("Email", "blue"), ("Help centre", "pink")], [("First cohort", 25, false)], null,
        [
            new("Rewrite the welcome email", Doing, Med, 4, 0, [0], 0), new("Record a two-minute tour", Todo, Med, 4, 5, [1], 0), new("Shorten the sign-up form", Done, High, 0, -5, [], -1), new("Measure time to first task", Todo, High, 0, 13, [], 0), new("Answer the ten most common questions", Todo, Low, 1, 18, [1], 0)
        ]);
        await transaction.CommitAsync();
        return new { code = "operator.demo_created", company = Company, signInAs = Owner, people = People.Length, projects = 3, tasks = 28 };
    }
}
