using RequirementStories.Application.Jobs;
using RequirementStories.Domain;

namespace RequirementStories.Api.Jobs;

// FR-GEN-01: jobs run in the background so the request returns at once. Each job gets its own scope,
// because the store and the runner use a scoped database context.
public sealed class JobService(IServiceScopeFactory scopes, ILogger<JobService> log)
{
    public string Start(JobRequest request)
    {
        _ = Task.Run(async () =>
        {
            using var scope = scopes.CreateScope();
            var runner = scope.ServiceProvider.GetRequiredService<JobRunner>();
            try
            {
                await runner.RunAsync(request, CancellationToken.None);
            }
            catch (Exception ex)
            {
                // FR-JOB-01: the job row shows the failure; the log keeps only the job id and exception type (NFR-05).
                log.LogError("job {JobId} stopped with {ExceptionType}", request.JobId, ex.GetType().Name);
            }
        });
        return request.JobId;
    }

    public async Task<Job?> CancelAsync(string jobId)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<JobRunner>().CancelAsync(jobId, CancellationToken.None);
    }
}
