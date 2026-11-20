using RequirementStories.Api.Settings;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Publishing;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;
using RequirementStories.Infrastructure;

namespace RequirementStories.Api.Jobs;

// FR-AUT-01..03: one scheduled run of one schedule. It lists the space, reads each page for its hash, and processes only
// pages that are New or Changed. Unchanged pages cause no LLM call and no file change. Runs never overlap, and a run never
// merges anything (FR-GH-03). Kept apart from the timer so a run can be driven directly in tests.
public sealed class ScheduledRunner(IServiceScopeFactory scopes, RuntimeSettings runtime, ILogger<ScheduledRunner> log)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task RunOnceAsync(ScheduleSettings schedule, CancellationToken ct)
    {
        // Reviewer ruling challenged: a schedule that asks for another destination must not silently write local output.
        if (!string.Equals(schedule.Destination, "local", StringComparison.OrdinalIgnoreCase))
        {
            log.LogWarning("schedule {Schedule} refused: only the local destination is supported in v0.9", schedule.Name);
            return;
        }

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

            // FR-AUT-03: list, then read each page for its hash. A page that cannot be read is skipped, not failed.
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

            // Ruling (Task 8): scheduled output is local only in v0.9; the schedule's Destination is not read yet.
            var options = new GenerationOptions("1.0", Granularity.PerRequirementHeading, settings.OllamaModel, ForceRegenerate: false);
            var request = new JobRequest(
                Guid.NewGuid().ToString("N"), planned, options, Destination.Local,
                settings.Area, settings.GitHubRepo, settings.GitHubBranch, Trigger: "schedule");

            var job = await services.GetRequiredService<JobRunnerFactory>().Create(source).RunAsync(request, ct);

            // Reviewer finding 5: only a job that published has written its files. A failed or cancelled job leaves the
            // hashes alone, so its pages are retried on the next run instead of being treated as Unchanged.
            if (job.Status != JobStatus.Published)
            {
                log.LogWarning("schedule {Schedule}: the run did not publish ({Status})", schedule.Name, job.Status);
                return;
            }

            // FR-TRC-02: record the hash of each page that was written, so the next run sees it as Unchanged.
            foreach (var item in job.Items.Where(i => i.Result is JobItemResult.Generated or JobItemResult.Cached))
                await hashes.SetAsync(item.SourceId, current[item.SourceId], string.Empty, ct);
        }
        finally
        {
            _gate.Release();
        }
    }
}
