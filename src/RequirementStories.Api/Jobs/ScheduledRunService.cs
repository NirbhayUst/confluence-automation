using RequirementStories.Api.Settings;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Publishing;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;
using RequirementStories.Infrastructure;

namespace RequirementStories.Api.Jobs;

// FR-AUT-01..04: runs each configured schedule every IntervalHours. Off unless SchedulesEnabled is set.
// A run lists the space, reads each page, and processes only pages that are New or Changed. Unchanged pages cause no
// LLM call and no file change. Runs never overlap, and a run never merges anything (FR-GH-03).
public sealed class ScheduledRunService(
    IServiceScopeFactory scopes,
    RuntimeSettings runtime,
    ILogger<ScheduledRunService> log) : BackgroundService
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var settings = runtime.Current;
        if (!settings.SchedulesEnabled || settings.Schedules.Count == 0)
            return;

        await Task.WhenAll(settings.Schedules.Select(schedule => RunForeverAsync(schedule, stop)));
    }

    private async Task RunForeverAsync(ScheduleSettings schedule, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(schedule, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // NFR-05: the log keeps the schedule name and the exception type only.
                log.LogError("schedule {Schedule} stopped with {ExceptionType}", schedule.Name, ex.GetType().Name);
            }

            try
            {
                await Task.Delay(TimeSpan.FromHours(schedule.IntervalHours), stop);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task RunOnceAsync(ScheduleSettings schedule, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            using var scope = scopes.CreateScope();
            var services = scope.ServiceProvider;
            var settings = runtime.Current;

            var source = new ConfluenceMcpSource(
                services.GetRequiredService<IMcpClient>(),
                services.GetRequiredService<IDocumentReader>(),
                new HashSet<string>(settings.ConfluenceSpaces, StringComparer.Ordinal));
            var hashes = services.GetRequiredService<IPublishedHashStore>();

            // FR-AUT-03: list, then read each page to get its hash. A page that cannot be read is skipped.
            var listed = (await source.ListItemsAsync(new SourceQuery(schedule.Space), ct)).Select(d => d.SourceId).ToList();
            var current = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var id in listed)
            {
                try
                {
                    current[id] = (await source.GetItemAsync(id, ct)).ContentHash;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning("page {SourceId} was skipped ({ExceptionType})", id, ex.GetType().Name);
                }
            }

            var last = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var id in listed)
                last[id] = await hashes.GetHashAsync(id, ct);

            var planned = ScheduledRunPlanner.PagesToRun(listed, current, last);
            if (planned.Count == 0)
            {
                log.LogInformation("schedule {Schedule}: no changed pages", schedule.Name);
                return;
            }

            // Ruling (Task 8): scheduled output is local only in v0.9; the schedule's Destination is not yet read.
            var options = new GenerationOptions("1.0", Granularity.PerRequirementHeading, settings.OllamaModel, ForceRegenerate: false);
            var request = new JobRequest(
                Guid.NewGuid().ToString("N"), planned, options, Destination.Local,
                settings.Area, settings.GitHubRepo, settings.GitHubBranch, Trigger: "schedule");

            var runner = services.GetRequiredService<JobRunnerFactory>().Create(source);
            var job = await runner.RunAsync(request, ct);

            // FR-TRC-02: record the hash of every page that was written, so the next run sees it as Unchanged.
            foreach (var item in job.Items.Where(i => i.Result is JobItemResult.Generated or JobItemResult.Cached))
                await hashes.SetAsync(item.SourceId, current[item.SourceId], string.Empty, ct);
        }
        finally
        {
            _gate.Release();
        }
    }
}
