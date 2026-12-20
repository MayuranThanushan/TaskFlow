using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskFlow.Infrastructure.Identity;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Infrastructure.Projects;

namespace TaskFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<TaskFlow.Application.Features.Notifications.ITaskWatchers, TaskFlow.Infrastructure.Notifications.TaskWatchers>();
        services.AddScoped<TaskFlow.Application.Features.Comments.ITaskComments, TaskFlow.Infrastructure.Projects.TaskComments>();
        services.AddScoped<TaskFlow.Application.Features.Notifications.IUserNotifications, TaskFlow.Infrastructure.Notifications.UserNotifications>();
        services.AddScoped<TaskFlow.Infrastructure.Workspaces.ProjectScope>();
        services.AddSingleton<TaskFlow.Infrastructure.Platform.IFileStore, TaskFlow.Infrastructure.Platform.LocalFileStore>();
        services.AddSingleton<TaskFlow.Infrastructure.Platform.IFileScanner, TaskFlow.Infrastructure.Platform.ClamAvScanner>();
        services.AddSingleton<TaskFlow.Infrastructure.Platform.IWebhookTransport, TaskFlow.Infrastructure.Platform.WebhookTransport>();
        services.AddScoped<TaskFlow.Application.Features.Platform.IAttachments, TaskFlow.Infrastructure.Platform.Attachments>();
        services.AddScoped<TaskFlow.Infrastructure.Platform.AttachmentSweeper>();
        services.AddScoped<TaskFlow.Infrastructure.Platform.WebhookPump>();
        services.AddScoped<TaskFlow.Infrastructure.Platform.CompanyOperations>();
        services.AddScoped<TaskFlow.Application.Features.Platform.IWorkspacePlatform, TaskFlow.Infrastructure.Workspaces.WorkspaceLifecycle>();
        services.AddScoped<TaskFlow.Application.Features.Planning.IPlanning, TaskFlow.Infrastructure.Planning.PlanningService>();
        services.AddScoped<TaskFlow.Infrastructure.Planning.RecurrenceGenerator>();
        services.AddDbContext<TaskFlowDbContext>(options =>
        {
            var connection = configuration.GetConnectionString("TaskFlow");
            if (string.IsNullOrWhiteSpace(connection))
                throw new PersistenceConfigurationException();
            options.UseMySQL(TaskFlowConnectionString.Normalize(connection));
        });
        services.AddDataProtection();
        services.AddSingleton(sp => new AccountSecuritySettings(sp.GetService<IConfiguration>() ?? configuration, sp.GetService<Microsoft.Extensions.Hosting.IHostEnvironment>()?.EnvironmentName ?? "Production"));
        services.AddScoped<TaskFlow.Application.Features.Workspaces.IWorkspaceInvitations, TaskFlow.Infrastructure.Workspaces.WorkspaceInvitations>();
        services.AddScoped<IAccountSecurity, AccountSecurityService>();
        services.AddSingleton<MfaSettings>();
        services.AddScoped<MfaService>();
        services.AddScoped<IMfaService>(sp => sp.GetRequiredService<MfaService>());
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));
        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 12;
            options.Password.RequireDigit = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireNonAlphanumeric = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        }).AddDefaultTokenProviders().AddRoles<IdentityRole<long>>().AddEntityFrameworkStores<TaskFlowDbContext>().AddSignInManager();
        services.AddOptions<IdentityOptions>().Configure<AccountSecuritySettings>((o, s) => o.SignIn.RequireConfirmedEmail = s.Enabled && s.RequireConfirmedEmail);
        services.AddScoped<TaskFlow.Application.Features.Tasks.ITaskService, TaskService>();
        services.AddScoped<TaskFlow.Application.Features.Dashboard.IDashboardService, DashboardService>();
        services.AddScoped<TaskFlow.Application.Features.Activity.IActivityService, ActivityService>();
        services.AddScoped<TaskFlow.Application.Features.Workspaces.IWorkspaceReads, TaskFlow.Infrastructure.Workspaces.WorkspaceReads>();
        services.AddScoped<TaskFlow.Application.Features.Workspaces.ISavedViews, TaskFlow.Infrastructure.Workspaces.WorkspaceReads>();
        services.AddScoped<ResourcePrecondition>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IProjectMembersService, ProjectMembersService>();
        services.AddScoped<IProjectAccess, ProjectAccess>();
        services.AddScoped<IProjectTransactions, ProjectTransactions>();
        services.AddScoped<TaskFlow.Application.Features.Workspaces.IWorkspaceTransactions, ProjectTransactions>();
        services.AddScoped<TaskFlow.Application.Features.Workspaces.IWorkspaceWrites, TaskFlow.Infrastructure.Workspaces.WorkspaceWrites>();
        services.AddScoped<TaskFlow.Application.Features.Workspaces.IWorkspaceDirectory, TaskFlow.Infrastructure.Workspaces.WorkspaceDirectory>();
        services.AddScoped<TaskFlow.Application.Features.Workspaces.IWorkspaceLifecycle, TaskFlow.Infrastructure.Workspaces.WorkspaceLifecycle>();
        services.AddScoped<TaskFlow.Application.Features.Workspaces.IWorkspaceAuditConsole, TaskFlow.Infrastructure.Workspaces.WorkspaceAuditConsole>();
        services.AddScoped<TaskFlow.Application.Features.Workspaces.IWorkspacePolicy, TaskFlow.Infrastructure.Workspaces.WorkspaceLifecycle>();
        services.AddSingleton<SecuritySignalWindow>();
        services.AddScoped<TaskFlow.Application.Features.Activity.ISecurityEvents, SecurityEvents>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddSingleton<UnknownUserPasswordCheck>();
        return services;
    }
}
