using FluentAssertions;
using RequirementStories.Application.Consolidation;
using RequirementStories.UnitTests.Fakes;

namespace RequirementStories.UnitTests.Consolidation;

// Grok consolidation: batching under the budget, the merge pass, and the output format.
public class ConsolidatorTests
{
    private const string Reply =
        "<<<FILE functional.md>>>\n# Functional\n\n## Scope\nA.\n" +
        "<<<FILE design.md>>>\n# Design\n\n## Integrations\nB.\n<<<END>>>";

    private static ConsolidationInput Input(string path, int size) =>
        new(path, path, "https://example.invalid/" + path, new string('x', size));

    [Fact]
    public async Task One_small_batch_is_one_call_and_no_merge()
    {
        var llm = new FakeLlmClient(Reply);
        var consolidator = new Consolidator(llm, "m", "rules", 60_000);

        var result = await consolidator.RunAsync([Input("BRD/a", 100)], CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Documents!.Functional.Should().Contain("## Scope");
        result.Documents.Design.Should().Contain("## Integrations");
        llm.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Documents_over_the_budget_are_batched_and_then_merged()
    {
        var llm = new FakeLlmClient(Reply, Reply);
        var consolidator = new Consolidator(llm, "m", "rules", 1_000);

        // Each 400-char document fits whole but two together exceed the 1,000 budget, so there are two batches.
        var result = await consolidator.RunAsync([Input("BRD/a", 400), Input("BRD/b", 400)], CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        llm.CallCount.Should().Be(2, "one call per batch and no merge call");
        // The batch results are joined: one title, every section kept.
        result.Documents!.Functional.Split('\n').Count(l => l.StartsWith("# ", StringComparison.Ordinal)).Should().Be(1);
        result.Documents.Functional.Split('\n').Count(l => l == "## Scope").Should().Be(2);
        result.Documents.Design.Split('\n').Count(l => l == "## Integrations").Should().Be(2);
    }

    [Fact]
    public void Joining_keeps_one_title_and_every_section_in_order()
    {
        var joined = Consolidator.JoinBatches(["# T\n\n## A\nx\n", "# T2\n\n## B\ny\n"]);

        joined.Should().Be("# T\n\n## A\nx\n\n## B\ny\n");
    }

    [Fact]
    public void Batches_stay_under_the_budget()
    {
        var consolidator = new Consolidator(new FakeLlmClient(), "m", "rules", 1_000);
        var inputs = Enumerable.Range(1, 6).Select(i => Input("p" + i, 300)).ToList();

        var batches = consolidator.Batch(inputs);

        batches.Should().HaveCountGreaterThan(1);
        batches.Sum(b => b.Count).Should().Be(6);
        foreach (var batch in batches)
            batch.Sum(d => d.Text.Length).Should().BeLessThan(1_000);
    }

    [Fact]
    public void A_document_larger_than_the_budget_is_split_into_parts()
    {
        var consolidator = new Consolidator(new FakeLlmClient(), "m", "rules", 1_000);

        var batches = consolidator.Batch([Input("BRD/huge", 5_000)]);

        var parts = batches.SelectMany(b => b).ToList();
        parts.Should().HaveCountGreaterThan(1);
        parts.Should().AllSatisfy(p => p.Title.Should().Contain("(part "));
    }

    [Fact]
    public async Task Reply_without_both_files_fails_the_run()
    {
        var consolidator = new Consolidator(new FakeLlmClient("only prose"), "m", "rules", 60_000);

        var result = await consolidator.RunAsync([Input("BRD/a", 10)], CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.FailureReason.Should().Contain("required format");
    }

    [Fact]
    public async Task A_reply_without_the_markers_is_retried_once()
    {
        var llm = new FakeLlmClient("only prose", Reply);
        var consolidator = new Consolidator(llm, "m", "rules", 60_000);

        var result = await consolidator.RunAsync([Input("BRD/a", 10)], CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        llm.CallCount.Should().Be(2, "the bad reply is retried with the same prompt");
    }

    [Fact]
    public async Task No_inputs_fails_without_calling_the_model()
    {
        var llm = new FakeLlmClient(Reply);

        var result = await new Consolidator(llm, "m", "rules", 60_000).RunAsync([], CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        llm.CallCount.Should().Be(0);
    }

    [Fact]
    public void Output_parser_rejects_files_in_the_wrong_order()
    {
        var swapped = "<<<FILE design.md>>>\n# D\n## x\n<<<FILE functional.md>>>\n# F\n## y\n<<<END>>>";

        ConsolidationOutput.TryParse(swapped, out var docs).Should().BeFalse();
        docs.Should().BeNull();
    }

    [Fact]
    public void Output_parser_rejects_a_file_without_a_level_two_heading()
    {
        var flat = "<<<FILE functional.md>>>\n# F\nno sections\n<<<FILE design.md>>>\n# D\n## x\n<<<END>>>";

        ConsolidationOutput.TryParse(flat, out _).Should().BeFalse();
    }

    [Fact]
    public void Text_chunker_keeps_every_part_within_the_limit()
    {
        var text = string.Join("\n\n", Enumerable.Range(1, 20).Select(i => new string((char)('a' + i % 26), 90)));

        var parts = TextChunker.Split(text, 300);

        parts.Should().HaveCountGreaterThan(1);
        parts.Should().AllSatisfy(p => p.Length.Should().BeLessThanOrEqualTo(300));
    }
}
