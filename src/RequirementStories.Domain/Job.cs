namespace RequirementStories.Domain;

// FR-JOB-01: every run is a job with one of these statuses.
public enum JobStatus
{
    Queued,
    Parsing,
    Generating,
    Publishing,
    Published,
    Failed,
    Cancelled,
}

// FR-JOB-02: what happened to one source item in a job.
public enum JobItemResult
{
    Generated,
    Cached,
    Blocked,
    Failed,
}

// FR-JOB-02: per-document result. ErrorMessage never contains a matched sensitive value (FR-SEC-01).
public sealed record JobItem(string SourceId, JobItemResult Result, string? ErrorMessage);

// FR-JOB-01..02, FR-GEN-05, FR-CFG-01: one run of the pipeline.
public sealed record Job(
    string Id,
    JobStatus Status,
    Destination Destination,
    string Area,
    string Model,
    string TemplateVersion,
    Granularity Granularity,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    string? FailureReason,
    IReadOnlyList<JobItem> Items,
    IReadOnlyList<string> PullRequestUrls,
    string? Repository,
    int TokensIn,
    int TokensOut,
    // FR-AUT-01: how the job was started. Defaults to manual so existing constructions still compile.
    string Trigger = "manual");

// FR-JOB-01, FR-JOB-03: the only legal status moves. Cancellation is allowed only while Queued or Generating.
public static class JobStatusTransitions
{
    private static readonly IReadOnlyDictionary<JobStatus, JobStatus[]> Allowed = new Dictionary<JobStatus, JobStatus[]>
    {
        [JobStatus.Queued] = [JobStatus.Parsing, JobStatus.Cancelled, JobStatus.Failed],
        [JobStatus.Parsing] = [JobStatus.Generating, JobStatus.Failed],
        [JobStatus.Generating] = [JobStatus.Publishing, JobStatus.Cancelled, JobStatus.Failed],
        [JobStatus.Publishing] = [JobStatus.Published, JobStatus.Failed],
        [JobStatus.Published] = [],
        [JobStatus.Failed] = [],
        [JobStatus.Cancelled] = [],
    };

    public static bool CanTransition(JobStatus from, JobStatus to) =>
        Allowed[from].Contains(to);

    public static JobStatus Transition(JobStatus from, JobStatus to) =>
        CanTransition(from, to)
            ? to
            : throw new InvalidOperationException($"job cannot move from {from} to {to}");

    // NFR-04: these are the statuses a restart must recover.
    public static bool IsInFlight(JobStatus status) =>
        status is JobStatus.Queued or JobStatus.Parsing or JobStatus.Generating or JobStatus.Publishing;
}
