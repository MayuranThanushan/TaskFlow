using System.Diagnostics;
using TaskFlow.Api.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.Api.Health;

public sealed class DatabaseReadinessCheck(DatabaseReadinessProbe probe, ILogger<DatabaseReadinessCheck> logger, ServiceTelemetry telemetry) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var started = Stopwatch.GetTimestamp();
        using var span = telemetry.Traces.StartActivity("database.readiness");
        if (span is not null) span.TraceStateString = null;
        string result = "cancelled";
        bool? ready = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            // The probe never sees this token: a caller that gives up only stops waiting.
            var outcome = await probe.RunAsync().WaitAsync(cancellationToken);
            result = outcome.Code;
            ready = outcome.Code == DatabaseReadinessProbe.Ready;
            return ready == true ? HealthCheckResult.Healthy() : Failure(outcome.Code, outcome.Schema);
        }
        finally
        {
            telemetry.Readiness(ready, result, Stopwatch.GetElapsedTime(started).TotalSeconds);
            span?.SetTag("result", result);
            if (ready != true) span?.SetStatus(ActivityStatusCode.Error);
        }
    }

    private HealthCheckResult Failure(string code, DatabaseSchemaState? schema = null)
    {
        if (schema is null) logger.LogWarning(new EventId(2002, "database.not_ready"), "Database readiness failed: {FailureCode}", code);
        else logger.LogWarning(new EventId(2002,"database.not_ready"),
            "Database readiness failed: {FailureCode}; {ExpectedMigrationCount} expected, {AppliedMigrationCount} applied, {PendingMigrationCount} pending, {UnexpectedMigrationCount} unrecognized. Run Repair-HostedDatabase.ps1 with the private migration connection before redeploying.",
            code,schema.ExpectedCount,schema.AppliedCount,schema.PendingMigrations.Length,schema.UnexpectedCount);
        return HealthCheckResult.Unhealthy();
    }
}

/// <summary>
/// One readiness check at a time, detached from any request. A cold TLS handshake to a hosted
/// database can outlast a health probe; cancelling it inside the MySQL driver throws from the
/// cancellation callback and discards the half-open connection. Letting it finish (bounded by the
/// connection and command timeouts) warms the pool, so the next probe answers quickly, and
/// concurrent probes share one attempt instead of opening more connections.
/// </summary>
public sealed class DatabaseReadinessProbe
{
    public const string Ready = "ready";
    public sealed record Outcome(string Code, DatabaseSchemaState? Schema = null);
    private readonly Lock gate = new();
    private Task<Outcome>? running;
    private readonly Func<Task<Outcome>> check;
    public DatabaseReadinessProbe(IServiceScopeFactory scopeFactory) => check = () => CheckAsync(scopeFactory);
    private DatabaseReadinessProbe(Func<Task<Outcome>> check) => this.check = check;
    /// <summary>Runs a supplied check under the same sharing and detachment rules; for tests.</summary>
    public static DatabaseReadinessProbe With(Func<Task<Outcome>> check) => new(check);

    public Task<Outcome> RunAsync()
    {
        lock (gate)
        {
            if (running is { IsCompleted: false }) return running;
            return running = Task.Run(check);
        }
    }

    private static async Task<Outcome> CheckAsync(IServiceScopeFactory scopeFactory)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<TaskFlowDbContext>();
            if (DatabaseSchemaState.IsSystemDatabase(database.Database.GetDbConnection().Database)) return new("database.system_schema");
            if (!await database.Database.CanConnectAsync()) return new("database.unreachable");
            var compiled = database.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
            var applied = (await database.Database.GetAppliedMigrationsAsync()).ToHashSet(StringComparer.Ordinal);
            // An older binary must not declare an unrecognized future schema ready.
            var schema = DatabaseSchemaState.Compare(compiled, applied);
            if (!schema.IsCurrent) return new("database.schema_mismatch", schema);
            // Verify a mapped table is readable, without changing schema or user data.
            await database.Users.AsNoTracking().Select(user => user.Id).Take(1).ToListAsync();
            return new(Ready);
        }
        catch (Exception error)
        {
            // Health responses and logs must not expose connection strings or database diagnostics.
            return new(error switch
            {
                PersistenceConfigurationException => "database.configuration_missing",
                DatabaseConnectionConfigurationException => "database.configuration_invalid",
                _ => "database.check_failed"
            });
        }
    }
}
