using RequirementStories.Application.Generation;
using RequirementStories.Application.Publishing;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;

namespace RequirementStories.Application.Jobs;

// FR-JOB-01: what one run needs. JobId is supplied by the caller so the run can be cancelled by id.
public sealed record JobRequest(
    string JobId,
    IReadOnlyList<string> ItemIds,
    GenerationOptions Options,
    Destination Destination,
    string Area,
    string Repo,
    string BaseBranch,
    // FR-AUT-01: "manual" or "schedule". Recorded on the Job.
    string Trigger = "manual");

// FR-JOB-01..03, NFR-04: persistence of job state.
public interface IJobStore
{
    Task SaveAsync(Job job, CancellationToken ct);
    Task<Job?> GetAsync(string id, CancellationToken ct);
    Task<IReadOnlyList<Job>> ListAsync(CancellationToken ct);
}

// FR-JOB-01..03, FR-PRS-05, FR-SEC-01, NFR-04. Documents are independent: a blocked or failed one never stops the rest.
public sealed class JobRunner(
    IRequirementSource source,
    ISensitiveDataScanner scanner,
    IStoryGenerator generator,
    IMarkdownRenderer renderer,
    IBrainPublisher publisher,
    IOutputWriter writer,
    IJobStore store,
    string outputRoot)
{
    public async Task<Job> RunAsync(JobRequest request, CancellationToken ct)
    {
        var job = new Job(
            request.JobId, JobStatus.Queued, request.Destination, request.Area,
            request.Options.Model, request.Options.TemplateVersion, request.Options.Granularity,
            DateTimeOffset.UtcNow, null, null, [], [], request.Repo, 0, 0, request.Trigger);
        await store.SaveAsync(job, ct);
        job = await MoveAsync(job, JobStatus.Parsing, ct);

        var items = new List<JobItem>();
        var generated = new List<(SourceItem Item, StorySet Set)>();

        foreach (var id in request.ItemIds)
        {
            ct.ThrowIfCancellationRequested();

            SourceItem item;
            try
            {
                item = await source.GetItemAsync(id, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                items.Add(new JobItem(id, JobItemResult.Failed, "could not read the document"));
                continue;
            }

            // FR-SEC-01, A12: a blocked document keeps only its type and location; its text is dropped here.
            // FR-SEC-01, A26: scan the text the LLM reads (RawContent when the connector set it, else the plain text).
            // Reviewer finding 2: scan the plain text and, when the connector set it, the raw text too. Markup can hide a
            // number from one of them; either one blocks the item.
            var plainScan = scanner.Scan(item.PlainText);
            var rawScan = item.RawContent is null ? null : scanner.Scan(item.RawContent);
            if (plainScan.Blocked || (rawScan?.Blocked ?? false))
            {
                var findings = rawScan is null ? plainScan.Findings : plainScan.Findings.Concat(rawScan.Findings);
                var where = string.Join("; ", findings.Select(f => $"{f.Type} at {f.Section}, line {f.Line}"));
                items.Add(new JobItem(id, JobItemResult.Blocked, $"Blocked: sensitive data detected ({where})"));
                continue;
            }

            if (job.Status == JobStatus.Parsing)
                job = await MoveAsync(job, JobStatus.Generating, ct);

            GenerationOutcome outcome;
            try
            {
                outcome = await generator.GenerateAsync(item, request.Options, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // FR-PRS-05 spirit: one item's failure (for example, no API key) never stops the job.
                items.Add(new JobItem(id, JobItemResult.Failed, "generation failed for this document"));
                continue;
            }
            if (!outcome.Succeeded)
            {
                items.Add(new JobItem(id, JobItemResult.Failed, outcome.FailureReason));
                continue;
            }

            items.Add(new JobItem(id, outcome.FromCache ? JobItemResult.Cached : JobItemResult.Generated, null));
            generated.Add((item, outcome.StorySet!));

            if (await IsCancelledAsync(job.Id, ct))
                return await CancelledAsync(job, items, ct);
        }

        if (await IsCancelledAsync(job.Id, ct))
            return await CancelledAsync(job, items, ct);

        if (job.Status == JobStatus.Parsing)
            job = await MoveAsync(job, JobStatus.Generating, ct);

        // FR-JOB-01: Published means something was written or a PR was opened. A job with no stories is a failure.
        if (generated.Count == 0)
        {
            var empty = job with
            {
                Items = items,
                FailureReason = "no document produced stories",
                FinishedAt = DateTimeOffset.UtcNow,
            };
            return await SetStatusAsync(empty, JobStatus.Failed, ct);
        }

        job = await MoveAsync(job, JobStatus.Publishing, ct);

        try
        {
            var pullRequests = new List<string>();
            if (request.Destination == Destination.Local)
            {
                var files = generated.Select(g => Render(g.Item, g.Set, request.Area)).ToList();
                if (files.Count > 0)
                    await writer.WriteAsync(files, outputRoot, ct);
            }
            else
            {
                var documents = generated.Select(g => new DocumentFiles(
                    g.Item.SourceId,
                    SourceIds.ShortHash(g.Item.SourceId),
                    g.Item.Title,
                    g.Item.ContentHash,
                    g.Set.Stories.Count,
                    [Render(g.Item, g.Set, request.Area)])).ToList();

                var results = await publisher.PublishAsync(
                    documents, new PublishOptions(request.Repo, request.BaseBranch, job.Id), ct);

                foreach (var result in results)
                {
                    if (result.PullRequestUrl is not null)
                        pullRequests.Add(result.PullRequestUrl);
                    if (!result.Succeeded)
                        ReplaceItem(items, result.SourceId, new JobItem(result.SourceId, JobItemResult.Failed, result.Error));
                }
            }

            var published = job with
            {
                Items = items,
                PullRequestUrls = pullRequests,
                FinishedAt = DateTimeOffset.UtcNow,
            };
            return await SetStatusAsync(published, JobStatus.Published, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // FR-JOB-01: a publish failure marks the job failed; the reason stays generic (no content, no secrets).
            var failed = job with
            {
                Items = items,
                FailureReason = "publishing failed",
                FinishedAt = DateTimeOffset.UtcNow,
            };
            return await SetStatusAsync(failed, JobStatus.Failed, ct);
        }
    }

    // NFR-04: a job still in flight when the process restarted cannot resume; it is marked failed with the reason.
    public async Task RecoverInterruptedAsync(CancellationToken ct)
    {
        foreach (var job in await store.ListAsync(ct))
        {
            if (!JobStatusTransitions.IsInFlight(job.Status))
                continue;
            var failed = job with
            {
                FailureReason = "interrupted by restart",
                FinishedAt = DateTimeOffset.UtcNow,
            };
            await SetStatusAsync(failed, JobStatus.Failed, ct);
        }
    }

    // FR-JOB-03: cancellation is honoured only while Queued or Generating.
    public async Task<Job?> CancelAsync(string jobId, CancellationToken ct)
    {
        var job = await store.GetAsync(jobId, ct);
        if (job is null)
            return null;
        if (!JobStatusTransitions.CanTransition(job.Status, JobStatus.Cancelled))
            return job;
        return await SetStatusAsync(job with { FinishedAt = DateTimeOffset.UtcNow }, JobStatus.Cancelled, ct);
    }

    private async Task<bool> IsCancelledAsync(string jobId, CancellationToken ct) =>
        (await store.GetAsync(jobId, ct))?.Status == JobStatus.Cancelled;

    private async Task<Job> CancelledAsync(Job job, List<JobItem> items, CancellationToken ct)
    {
        var current = await store.GetAsync(job.Id, ct) ?? job;
        return current with { Items = items, FinishedAt = DateTimeOffset.UtcNow };
    }

    private async Task<Job> MoveAsync(Job job, JobStatus to, CancellationToken ct) =>
        await SetStatusAsync(job, JobStatusTransitions.Transition(job.Status, to), ct);

    private async Task<Job> SetStatusAsync(Job job, JobStatus status, CancellationToken ct)
    {
        var next = job with { Status = status };
        await store.SaveAsync(next, ct);
        return next;
    }

    private RenderedFile Render(SourceItem item, StorySet set, string area) =>
        renderer.Render(set, new PublicationContext(area, item.Title, item.SourceType, item.SourceId, item.SourceLocation, item.ContentHash));

    private static void ReplaceItem(List<JobItem> items, string sourceId, JobItem replacement)
    {
        var index = items.FindIndex(i => i.SourceId == sourceId);
        if (index >= 0)
            items[index] = replacement;
    }
}
