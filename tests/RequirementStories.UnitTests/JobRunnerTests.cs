using FluentAssertions;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Publishing;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;
using RequirementStories.UnitTests.Fakes;

namespace RequirementStories.UnitTests;

// FR-JOB-01..03, FR-SEC-01, FR-PRS-05, NFR-04: one job runs parse, scan, generate, render, write, with per-item results.
public class JobRunnerTests
{
    private static readonly GenerationOptions Options = new("1.0", Granularity.PerRequirementHeading, "claude-sonnet-5-5", false);

    private const string ValidJson = """
        {"summary":"s","stories":[{"title":"t","role":"r","capability":"c","benefit":"b","priority":"Must",
        "acceptanceCriteria":["Given x, when y, then z"],"assumptions":[],"openQuestions":[],"sourceReferences":["Login"]}]}
        """;

    private static SourceItem Doc(string id, string text) => new(
        id, id, "local", "brain/requirements/" + id, "hash-" + id, text,
        [new Section("Login", text)], 0, DateTimeOffset.UnixEpoch);

    private static JobRequest Request(params string[] ids) => new(
        JobId: "job1", ItemIds: ids, Options: Options, Destination: Destination.Local,
        Area: "auth", Repo: "example/brain", BaseBranch: "main");

    [Fact]
    public async Task Job_with_blocked_and_failed_items_still_publishes_others()
    {
        var source = new FakeRequirementSource(
            Doc("good", "Users sign in."),
            Doc("blocked", "BLOCK card 4111 1111 1111 1111"),
            Doc("failing", "Users reset passwords."));
        var llm = new FakeLlmClient(ValidJson, "not json", "still not json");
        var writer = new FakeOutputWriter();
        var runner = new JobRunner(source, new FakeScanner(), new StoryGenerator(llm, new InMemoryStorySetCache()),
            new FakeRenderer(), new FakeBrainPublisher(), writer, new InMemoryJobStore(), "out");

        var job = await runner.RunAsync(Request("good", "blocked", "failing"), CancellationToken.None);

        job.Status.Should().Be(JobStatus.Published);
        job.Items.Select(i => i.Result).Should().Equal(JobItemResult.Generated, JobItemResult.Blocked, JobItemResult.Failed);
        writer.Written.Should().ContainSingle().Which.Should().Contain("good");
        job.Items.Single(i => i.Result == JobItemResult.Blocked).ErrorMessage.Should().NotContain("4111");
    }

    [Fact]
    public async Task Unreadable_source_is_recorded_and_the_job_continues()
    {
        var source = new FakeRequirementSource(Doc("good", "Users sign in."));
        var runner = new JobRunner(source, new FakeScanner(), new StoryGenerator(new FakeLlmClient(ValidJson), new InMemoryStorySetCache()),
            new FakeRenderer(), new FakeBrainPublisher(), new FakeOutputWriter(), new InMemoryJobStore(), "out");

        var job = await runner.RunAsync(Request("missing", "good"), CancellationToken.None);

        job.Status.Should().Be(JobStatus.Published);
        job.Items.Select(i => i.Result).Should().Equal(JobItemResult.Failed, JobItemResult.Generated);
    }

    [Fact]
    public async Task Restart_marks_inflight_jobs_failed()
    {
        var store = new InMemoryJobStore();
        await store.SaveAsync(new Job("old", JobStatus.Generating, Destination.Local, "auth", "m", "1.0",
            Granularity.PerRequirementHeading, DateTimeOffset.UnixEpoch, null, null, [], [], null, 0, 0), CancellationToken.None);
        var runner = new JobRunner(new FakeRequirementSource(), new FakeScanner(), new StoryGenerator(new FakeLlmClient(), new InMemoryStorySetCache()),
            new FakeRenderer(), new FakeBrainPublisher(), new FakeOutputWriter(), store, "out");

        await runner.RecoverInterruptedAsync(CancellationToken.None);

        var recovered = await store.GetAsync("old", CancellationToken.None);
        recovered!.Status.Should().Be(JobStatus.Failed);
        recovered.FailureReason.Should().Contain("restart");
    }

    [Fact]
    public async Task Cancelled_job_does_not_publish()
    {
        var store = new InMemoryJobStore();
        JobRunner? runner = null;
        var generator = new CancellingGenerator(() => runner!.CancelAsync("job1", CancellationToken.None));
        var writer = new FakeOutputWriter();
        runner = new JobRunner(new FakeRequirementSource(Doc("good", "Users sign in.")), new FakeScanner(), generator,
            new FakeRenderer(), new FakeBrainPublisher(), writer, store, "out");

        var job = await runner.RunAsync(Request("good"), CancellationToken.None);

        job.Status.Should().Be(JobStatus.Cancelled);
        writer.Written.Should().BeEmpty();
    }

    [Fact]
    public async Task Generator_exception_marks_the_item_failed_and_job_continues()
    {
        var source = new FakeRequirementSource(Doc("boom", "Users sign in."), Doc("good", "Users reset passwords."));
        var generator = new ThrowingOnceGenerator("boom");
        var runner = new JobRunner(source, new FakeScanner(), generator,
            new FakeRenderer(), new FakeBrainPublisher(), new FakeOutputWriter(), new InMemoryJobStore(), "out");

        var job = await runner.RunAsync(Request("boom", "good"), CancellationToken.None);

        job.Status.Should().Be(JobStatus.Published);
        job.Items.Select(i => i.Result).Should().Equal(JobItemResult.Failed, JobItemResult.Generated);
        job.Items[0].ErrorMessage.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Job_where_no_document_produced_stories_is_failed_not_published()
    {
        var runner = new JobRunner(new FakeRequirementSource(Doc("only", "Users sign in.")), new FakeScanner(),
            new StoryGenerator(new FakeLlmClient("not json", "not json"), new InMemoryStorySetCache()),
            new FakeRenderer(), new FakeBrainPublisher(), new FakeOutputWriter(), new InMemoryJobStore(), "out");

        var job = await runner.RunAsync(Request("only"), CancellationToken.None);

        job.Status.Should().Be(JobStatus.Failed);
        job.FailureReason.Should().Contain("no document");
    }

    private sealed class ThrowingOnceGenerator(string failingId) : IStoryGenerator
    {
        public Task<GenerationOutcome> GenerateAsync(SourceItem item, GenerationOptions options, CancellationToken ct)
        {
            if (item.SourceId == failingId)
                throw new InvalidOperationException("model service unavailable");
            return Task.FromResult(GenerationOutcome.Success(new StorySet(item.SourceId, "s", [], "m", "1.0", options.Granularity), fromCache: false));
        }
    }

    // Cancels the job while it is generating, so the runner must stop before publishing.
    private sealed class CancellingGenerator(Func<Task> onGenerate) : IStoryGenerator
    {
        public async Task<GenerationOutcome> GenerateAsync(SourceItem item, GenerationOptions options, CancellationToken ct)
        {
            await onGenerate();
            return GenerationOutcome.Success(new StorySet(item.SourceId, "s", [], "m", "1.0", options.Granularity), fromCache: false);
        }
    }
}
