using FluentAssertions;
using RequirementStories.Application.Generation;

namespace RequirementStories.UnitTests.Generation;

// Output checks for the three requirement-document generators (see docs/superpowers/plans/2026-12-01-generate-from-all-three.md).
public class RequirementDocTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "rs-reqdoc-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static string FullDocument(params string[] order) =>
        "# Title\n\n" + string.Join("\n\n", order.Select(h => $"## {h}\n\ntext")) + "\n";

    [Fact]
    public void Template_accepts_all_fourteen_headings_in_order()
    {
        var doc = string.Join("\n\n", RequirementDocTemplate.Headings.Select((h, i) => $"## {i + 1}. {h}\n\ntext"));
        RequirementDocTemplate.Validate(doc).Should().BeEmpty();
    }

    [Fact]
    public void Template_reports_a_missing_heading()
    {
        var headings = RequirementDocTemplate.Headings.Where(h => h != "Success Metrics");
        RequirementDocTemplate.Validate(FullDocument(headings.ToArray())).Should().ContainSingle()
            .Which.Should().Contain("Success Metrics");
    }

    [Fact]
    public void Template_reports_headings_out_of_order()
    {
        var headings = RequirementDocTemplate.Headings.ToArray();
        (headings[0], headings[1]) = (headings[1], headings[0]);
        RequirementDocTemplate.Validate(FullDocument(headings)).Should().NotBeEmpty();
    }

    [Fact]
    public void Prompts_name_the_method_and_say_no_questions()
    {
        var sb = RequirementDocPrompts.Build(RequirementDocPrompts.SpecKit, "T", "https://x/1", "body");
        sb.Should().Contain("speckit-specify").And.Contain("speckit-clarify");
        sb.Should().Contain("cannot ask questions");
        RequirementDocPrompts.Build(RequirementDocPrompts.Superpowers, "T", "u", "b").Should().Contain("superpowers:brainstorming");
    }

    [Fact]
    public async Task Run_saves_valid_outputs_and_skips_invalid_ones()
    {
        var valid = FullDocument(RequirementDocTemplate.Headings.Select((h, i) => $"{i + 1}. {h}").ToArray());
        var agent = new FakeAgent(prompt => prompt.Contains("speckit-specify")
            ? HeadlessResult.Success("no headings here")
            : HeadlessResult.Success(valid));

        var results = await RequirementDocRun.ExecuteAsync("Instant Refunds Decision Brief", "https://x/557057", "body", _folder, agent, default);

        results.Should().HaveCount(3);
        results.Single(r => r.Generator == "speckit").Saved.Should().BeFalse();
        results.Single(r => r.Generator == "speckit").Reason.Should().Contain("template");
        var saved = results.Where(r => r.Saved).ToList();
        saved.Select(r => r.Generator).Should().BeEquivalentTo(["superpowers", "claude"]);
        File.Exists(Path.Combine(_folder, "superpowers", "instant-refunds-decision-brief-requirements.md")).Should().BeTrue();
    }

    [Fact]
    public async Task Run_records_a_failed_run_and_continues()
    {
        var valid = FullDocument(RequirementDocTemplate.Headings.ToArray());
        var agent = new FakeAgent(prompt => prompt.Contains("superpowers:brainstorming")
            ? HeadlessResult.Failure("timed out")
            : HeadlessResult.Success(valid));

        var results = await RequirementDocRun.ExecuteAsync("T", "u", "b", _folder, agent, default);

        results.Single(r => r.Generator == "superpowers").Reason.Should().Be("timed out");
        results.Count(r => r.Saved).Should().Be(2);
    }

    [Fact]
    public async Task Run_reports_each_generator_as_it_starts_and_finishes()
    {
        var valid = FullDocument(RequirementDocTemplate.Headings.ToArray());
        var agent = new FakeAgent(prompt => prompt.Contains("speckit-specify")
            ? HeadlessResult.Failure("timed out")
            : HeadlessResult.Success(valid));
        var events = new List<string>();

        await RequirementDocRun.ExecuteAsync("T", "u", "b", _folder, agent, default,
            onStarted: g => events.Add($"start:{g}"),
            onFinished: r => events.Add($"{(r.Saved ? "saved" : "failed")}:{r.Generator}"));

        events.Should().Equal(
            "start:superpowers", "saved:superpowers",
            "start:speckit", "failed:speckit",
            "start:claude", "saved:claude");
    }

    [Theory]
    [InlineData("Instant Refunds Decision Brief", "instant-refunds-decision-brief")]
    [InlineData("  Mixed: Case & Symbols!  ", "mixed-case-symbols")]
    [InlineData("!!!", "page")]
    public void Slug_follows_the_title(string title, string expected) =>
        RequirementDocRun.Slug(title).Should().Be(expected);

    private sealed class FakeAgent(Func<string, HeadlessResult> answer) : IHeadlessAgent
    {
        public Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct) => Task.FromResult(answer(prompt));
    }
}
