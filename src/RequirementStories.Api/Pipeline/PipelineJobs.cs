using RequirementStories.Application.Pipeline;
using RequirementStories.Domain;

namespace RequirementStories.Api.Pipeline;

// Starts pipeline runs in the background. Each run gets its own DI scope, so its database context is not shared with
// the request that started it. The request returns at once with the job id; the client polls GET /api/v1/pipeline/{id}.
public sealed class PipelineJobs(IServiceScopeFactory scopes, ILogger<PipelineJobs> logger)
{
    public async Task<string> StartAsync(string spaceKey, string rootFolderId, CancellationToken ct)
    {
        var jobId = Guid.NewGuid().ToString("N");

        // Save the job as Queued before answering, so the id can be polled straight away.
        using (var scope = scopes.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IJobStore>();
            await store.SaveAsync(
                new Job(jobId, JobStatus.Queued, string.Empty, rootFolderId, DateTimeOffset.UtcNow, null, null, [], []), ct);
        }

        _ = Task.Run(() => RunAsync(jobId, spaceKey, rootFolderId));
        return jobId;
    }

    private async Task RunAsync(string jobId, string spaceKey, string rootFolderId)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var runner = scope.ServiceProvider.GetRequiredService<PipelineRunner>();
            await runner.RunAsync(jobId, spaceKey, rootFolderId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Only the exception type is logged: messages can carry page text.
            logger.LogWarning("pipeline job {JobId} stopped with {Type}", jobId, ex.GetType().Name);
        }
    }
}
