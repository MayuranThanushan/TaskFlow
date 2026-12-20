using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Domain.Entities;
using TaskFlow.Infrastructure.Identity;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Platform;
namespace TaskFlow.Api.Operations;

// --operator=diagnostics|plan|purge --company=ID --by=NAME --reason=TEXT [--plan=KEY --state=STATE --grace-days=N] [--confirm=ID]
// --operator=demo (Development only; password from TASKFLOW_DEMO_PASSWORD)
public static class OperatorCommand
{
    public static bool IsRequested(string[] args) => args.Any(a => a.StartsWith("--operator", StringComparison.Ordinal));
    public static async Task<int> ExecuteAsync(string[] args, IServiceProvider services, IHostEnvironment environment, TextWriter output)
    {
        void Report(object value) => output.WriteLine(JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        try
        {
            var options = args.Select(a => a.Split('=', 2)).ToDictionary(p => p[0], p => p.ElementAtOrDefault(1) ?? "", StringComparer.Ordinal); var mode = options["--operator"];
            string[] allowed = mode switch { "diagnostics" => [], "plan" => ["--plan", "--state", "--grace-days"], "purge" => ["--confirm"], "demo" => [], _ => throw new ArgumentException("Unknown operation.") };
            if (options.Keys.Any(k => k != "--operator" && !allowed.Contains(k) && (mode == "demo" || k is not ("--company" or "--by" or "--reason")))) throw new ArgumentException("Unsupported option.");
            var db = services.GetRequiredService<TaskFlowDbContext>();
            if (!db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal).SetEquals(await db.Database.GetAppliedMigrationsAsync())) throw new ArgumentException("Apply database migrations first.");
            if (mode == "demo")
            {
                if (!environment.IsDevelopment()) throw new ArgumentException("Demo data is available only in Development.");
                Report(await DemoData.CreateAsync(db, services.GetRequiredService<UserManager<ApplicationUser>>(), Environment.GetEnvironmentVariable("TASKFLOW_DEMO_PASSWORD") ?? "", services.GetRequiredService<TimeProvider>())); return 0;
            }
            string Option(string key) => options.GetValueOrDefault(key) ?? ""; var request = new OperatorRequest(long.TryParse(Option("--company"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0, Option("--by"), Option("--reason"));
            var operations = services.GetRequiredService<CompanyOperations>();
            Report(mode switch
            {
                "plan" => await operations.SetPlanAsync(request, Option("--plan"), Enum.TryParse<PlanState>(Option("--state"), out var state) && state.ToString() == Option("--state") ? state : throw new ArgumentException("Unknown plan state."), options.ContainsKey("--grace-days") ? int.Parse(Option("--grace-days"), CultureInfo.InvariantCulture) : 14),
                // Deleting a company requires repeating its ID; anything else is a dry run.
                "purge" => await operations.PurgeAsync(request, Option("--confirm") == Option("--company")),
                _ => await operations.DiagnosticsAsync(request)
            });
            return 0;
        }
        catch (ArgumentException invalid) { Report(new { code = "operator.invalid", message = invalid.Message }); return 1; }
        catch (Exception error) { Report(new { code = "operator.failed", type = error.GetType().Name, message = "Nothing was committed. Raw diagnostics withheld." }); return 1; }
    }
}
