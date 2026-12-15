using FluentAssertions;
using RequirementStories.Application.Collection;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Pipeline;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;
using RequirementStories.UnitTests.Fakes;

namespace RequirementStories.UnitTests.Pipeline;

// The pipeline end to end, with fakes for Confluence, Grok, Claude and the file system.
public class PipelineRunnerTests
{
    private const string Consolidated =
        "<<<FILE functional.md>>>\n# Functional\n\n## Scope\nPayments.\n\n" +
        "<<<FILE design.md>>>\n# Design\n\n## System Architecture\nOne service.\n<<<END>>>";

    private static readonly string ValidSpec = string.Join("\n\n",
        "# Specification",
        "## Overview", "Overview text.",
        "## User Scenarios", "Scenario text.",
        "## Requirements", "FR-001 [Source: Functional].",
        "## Non-Functional Requirements", "NFR-001.",
        "## Assumptions", "None.",
        "## Open Questions", "None.",
        "## Success Criteria", "Done.");

    private static CollectedProject Project(params CollectedDocument[] documents) =>
        new("root-1", "Cash Payment", documents, []);

    private static CollectedDocument Doc(string id, string path, string markdown) =>
        new(id, "Title " + id, path, "https://example.invalid/wiki/x/" + id, markdown, []);

    private static PipelineRunner Runner(
        IConfluenceCollector collector, ILlmClient llm, IHeadlessAgent agent, MemoryWriter writer, MemoryJobStore store) =>
        new(collector, new FakeScanner(), new FakeReader(), llm, agent, new FakePrompts(), writer, store,
            new PipelineOptions("general", "test-model", 60_000));

    [Fact]
    public async Task Happy_path_writes_both_consolidated_files_and_both_specs()
    {
        var writer = new MemoryWriter();
        var store = new MemoryJobStore();
        var llm = new FakeLlmClient(Consolidated);
        var agent = new FakeAgent(HeadlessResult.Success(ValidSpec), HeadlessResult.Success(ValidSpec));
        var collector = new FakeCollector(Project(
            Doc("1", "Functional/FD - Payment", "# FD\n\nPay by card."),
            Doc("2", "Technical Design/TD - Payment", "# TD\n\nUse a queue.")));

        var job = await Runner(collector, llm, agent, writer, store).RunAsync("job-1", "KEY", "root-1", CancellationToken.None);

        job.Status.Should().Be(JobStatus.Published);
        job.Project.Should().Be("Cash Payment");
        writer.Files.Keys.Should().BeEquivalentTo(
            "userstories/general/cash-payment/functional.md",
            "userstories/general/cash-payment/design.md",
            "userstories/general/cash-payment/Superpower/specs/spec.md",
            "userstories/general/cash-payment/SpecKit/spec.md");
        job.Outputs.Should().HaveCount(4);
        job.Items.Where(i => i.Result == JobItemResult.Generated).Should().HaveCount(4);
    }

    [Fact]
    public async Task Each_spec_run_gets_only_the_two_consolidated_files_as_input()
    {
        var agent = new FakeAgent(HeadlessResult.Success(ValidSpec), HeadlessResult.Success(ValidSpec));
        var collector = new FakeCollector(Project(Doc("1", "BRD/Payments", "# BRD\n\nFunds move.")));

        await Runner(collector, new FakeLlmClient(Consolidated), agent, new MemoryWriter(), new MemoryJobStore())
            .RunAsync("job-2", "KEY", "root-1", CancellationToken.None);

        agent.Prompts.Should().HaveCount(2);
        agent.Prompts[0].Should().Contain("[prompt:superpower.md]").And.Contain("<<<INPUT functional.md>>>").And.Contain("<<<INPUT design.md>>>");
        agent.Prompts[1].Should().Contain("[prompt:speckit.md]");
        agent.Prompts.Should().AllSatisfy(p => p.Should().NotContain("Funds move."));
    }

    [Fact]
    public async Task The_two_spec_runs_run_at_the_same_time_and_are_written_in_a_fixed_order()
    {
        var agent = new BarrierAgent(runs: 2, ValidSpec);
        var writer = new MemoryWriter();
        var collector = new FakeCollector(Project(Doc("1", "BRD/Payments", "# BRD\n\nFunds move.")));

        var job = await Runner(collector, new FakeLlmClient(Consolidated), agent, writer, new MemoryJobStore())
            .RunAsync("job-par", "KEY", "root-1", CancellationToken.None);

        // Each run waits until both have started, so a sequential runner would time out here instead of publishing.
        job.Status.Should().Be(JobStatus.Published);
        job.Outputs.Should().EndWith([
            "userstories/general/cash-payment/Superpower/specs/spec.md",
            "userstories/general/cash-payment/SpecKit/spec.md",
        ]);
    }

    // Each run returns only after every expected run has started (or fails after five seconds).
    private sealed class BarrierAgent(int runs, string reply) : IHeadlessAgent
    {
        private readonly TaskCompletionSource _allStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _started;

        public async Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct)
        {
            if (Interlocked.Increment(ref _started) == runs)
                _allStarted.SetResult();
            var finished = await Task.WhenAny(_allStarted.Task, Task.Delay(TimeSpan.FromSeconds(5), ct));
            return finished == _allStarted.Task
                ? HeadlessResult.Success(reply)
                : HeadlessResult.Failure("the other spec run never started");
        }
    }

    [Fact]
    public async Task Blocked_document_is_skipped_and_the_rest_continue()
    {
        var writer = new MemoryWriter();
        var store = new MemoryJobStore();
        var collector = new FakeCollector(Project(
            Doc("1", "BRD/Safe", "# Safe\n\nFine."),
            Doc("2", "BRD/Risky", $"# Risky\n\n{FakeScanner.Marker}")));

        var job = await Runner(collector, new FakeLlmClient(Consolidated),
                new FakeAgent(HeadlessResult.Success(ValidSpec), HeadlessResult.Success(ValidSpec)), writer, store)
            .RunAsync("job-3", "KEY", "root-1", CancellationToken.None);

        job.Status.Should().Be(JobStatus.Published);
        job.Items.Should().Contain(i => i.Path == "BRD/Risky" && i.Result == JobItemResult.Blocked);
        job.Items.Single(i => i.Path == "BRD/Risky").ErrorMessage.Should().NotContain(FakeScanner.Marker);
    }

    [Fact]
    public async Task Failed_spec_check_keeps_the_consolidated_files_and_fails_the_job()
    {
        var writer = new MemoryWriter();
        var collector = new FakeCollector(Project(Doc("1", "BRD/Payments", "# BRD\n\nFunds move.")));
        var agent = new FakeAgent(HeadlessResult.Success("just some text"), HeadlessResult.Failure("Claude Code exited with code 1"));

        var job = await Runner(collector, new FakeLlmClient(Consolidated), agent, writer, new MemoryJobStore())
            .RunAsync("job-4", "KEY", "root-1", CancellationToken.None);

        job.Status.Should().Be(JobStatus.Failed);
        job.FailureReason.Should().Contain("no specification passed").And.Contain("functional.md and design.md were still written");
        writer.Files.Keys.Should().Contain(k => k.EndsWith("functional.md")).And.Contain(k => k.EndsWith("design.md"));
        job.Items.Should().Contain(i => i.Result == JobItemResult.Failed && i.ErrorMessage!.Contains("Claude Code exited"));
    }

    [Fact]
    public async Task Collector_failure_gives_a_generic_reason()
    {
        var job = await Runner(new FakeCollector(null, fail: true), new FakeLlmClient(), new FakeAgent(), new MemoryWriter(), new MemoryJobStore())
            .RunAsync("job-5", "KEY", "root-1", CancellationToken.None);

        job.Status.Should().Be(JobStatus.Failed);
        job.FailureReason.Should().Be("could not read the Confluence root folder");
    }

    [Fact]
    public async Task Root_with_no_documents_fails()
    {
        var job = await Runner(new FakeCollector(Project()), new FakeLlmClient(), new FakeAgent(), new MemoryWriter(), new MemoryJobStore())
            .RunAsync("job-6", "KEY", "root-1", CancellationToken.None);

        job.Status.Should().Be(JobStatus.Failed);
        job.FailureReason.Should().Contain("no documents");
    }

    [Fact]
    public async Task Grok_reply_in_the_wrong_format_fails_the_job()
    {
        var collector = new FakeCollector(Project(Doc("1", "BRD/Payments", "# BRD\n\nFunds move.")));

        var job = await Runner(collector, new FakeLlmClient("not the format"), new FakeAgent(), new MemoryWriter(), new MemoryJobStore())
            .RunAsync("job-7", "KEY", "root-1", CancellationToken.None);

        job.Status.Should().Be(JobStatus.Failed);
        job.FailureReason.Should().Contain("required format");
    }

    [Theory]
    [InlineData("Cash Payment", "cash-payment")]
    [InlineData("CashPayment", "cashpayment")]
    [InlineData("Payments (v2) / Phase 1", "payments-v2-phase-1")]
    [InlineData("   ", "project")]
    public void Slugify_makes_a_safe_folder_name(string title, string expected) =>
        PipelineRunner.Slugify(title).Should().Be(expected);
}
