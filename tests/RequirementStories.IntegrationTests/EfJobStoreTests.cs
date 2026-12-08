using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using RequirementStories.Application.Pipeline;
using RequirementStories.Domain;
using RequirementStories.Infrastructure;
using RequirementStories.IntegrationTests.Fixtures;

namespace RequirementStories.IntegrationTests;

// Job state survives a restart because it lives in SQLite.
public class EfJobStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rs-db-" + Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_dir, "jobs.db");

    public EfJobStoreTests() => Directory.CreateDirectory(_dir);

    private AppDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={DbPath}").Options;
        var context = new AppDbContext(options);
        DatabaseSchema.Ensure(context);
        return context;
    }

    private static Job SampleJob(string id, JobStatus status) => new(
        id, status, "CashPayment", "2064385", DateTimeOffset.UnixEpoch, null, null,
        [
            new JobItem("1", "Functional/FD - Payment", JobItemResult.Generated, null),
            new JobItem("2", "BRD/Risky", JobItemResult.Blocked, "Blocked: sensitive data detected"),
        ],
        ["brain/userstories/general/cashpayment/functional.md"]);

    [Fact]
    public async Task Save_and_get_round_trips_the_job()
    {
        await using var context = NewContext();
        var store = new EfJobStore(context);
        var job = SampleJob("job1", JobStatus.Published);

        await store.SaveAsync(job, CancellationToken.None);
        var loaded = await store.GetAsync("job1", CancellationToken.None);

        loaded.Should().BeEquivalentTo(job);
    }

    [Fact]
    public async Task Restart_marks_inflight_job_failed_when_reopened_from_disk()
    {
        await using (var first = NewContext())
        {
            await new EfJobStore(first).SaveAsync(SampleJob("job2", JobStatus.Generating), CancellationToken.None);
        }

        await using var second = NewContext();
        var store = new EfJobStore(second);
        var runner = new PipelineRunner(
            new Fakes.NoCollector(), new Fakes.NoScanner(), new Fakes.NoReader(), new Fakes.NoLlm(), new Fakes.NoAgent(),
            new Fakes.NoPrompts(), new Fakes.NoWriter(), store, new PipelineOptions("general", "m", 1000));

        await runner.RecoverInterruptedAsync(CancellationToken.None);

        var recovered = await store.GetAsync("job2", CancellationToken.None);
        recovered!.Status.Should().Be(JobStatus.Failed);
        recovered.FailureReason.Should().Contain("restart");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
