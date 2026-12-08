namespace RequirementStories.Domain;

// Every run is a job with one of these statuses.
public enum JobStatus
{
    Queued,
    Parsing,
    Generating,
    Publishing,
    Published,
    Failed,
}

// What happened to one Confluence document in a job.
public enum JobItemResult
{
    Generated,
    Blocked,
    Failed,
}

// Per-document result. ErrorMessage never contains a matched sensitive value.
public sealed record JobItem(string SourceId, string Path, JobItemResult Result, string? ErrorMessage);

// One pipeline run for one Confluence root folder.
public sealed record Job(
    string Id,
    JobStatus Status,
    string Project,
    string RootFolderId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    string? FailureReason,
    IReadOnlyList<JobItem> Items,
    // Repo-relative paths of the files written by the run.
    IReadOnlyList<string> Outputs);

// Only these status moves are legal. A job never moves backwards.
public static class JobStatusTransitions
{
    private static readonly IReadOnlyDictionary<JobStatus, JobStatus[]> Allowed = new Dictionary<JobStatus, JobStatus[]>
    {
        [JobStatus.Queued] = [JobStatus.Parsing, JobStatus.Failed],
        [JobStatus.Parsing] = [JobStatus.Generating, JobStatus.Failed],
        [JobStatus.Generating] = [JobStatus.Publishing, JobStatus.Failed],
        [JobStatus.Publishing] = [JobStatus.Published, JobStatus.Failed],
        [JobStatus.Published] = [],
        [JobStatus.Failed] = [],
    };

    public static bool CanTransition(JobStatus from, JobStatus to) => Allowed[from].Contains(to);

    public static JobStatus Transition(JobStatus from, JobStatus to) =>
        CanTransition(from, to)
            ? to
            : throw new InvalidOperationException($"job cannot move from {from} to {to}");

    // A restart cannot resume these; they are marked failed.
    public static bool IsInFlight(JobStatus status) =>
        status is JobStatus.Queued or JobStatus.Parsing or JobStatus.Generating or JobStatus.Publishing;
}
