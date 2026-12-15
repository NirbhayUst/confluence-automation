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
        // The batch results are joined: one title, and a heading repeated by both batches appears once.
        result.Documents!.Functional.Split('\n').Count(l => l.StartsWith("# ", StringComparison.Ordinal)).Should().Be(1);
        result.Documents.Functional.Split('\n').Count(l => l == "## Scope").Should().Be(1);
        result.Documents.Design.Split('\n').Count(l => l == "## Integrations").Should().Be(1);
    }

    [Fact]
    public void Joining_merges_sections_with_the_same_heading_in_first_seen_order()
    {
        var joined = Consolidator.JoinBatches([
            "# Functional\n\n## Scope\nPayments.\n\n## Open Questions\n- Q1\n",
            "# Functional\n\n## Features\nRefunds.\n\n## scope\nCards.\n\n## Open Questions\n- Q2\n",
        ]);

        joined.Should().Be(
            "# Functional\n\n" +
            "## Scope\nPayments.\n\nCards.\n\n" +
            "## Open Questions\n- Q1\n\n- Q2\n\n" +
            "## Features\nRefunds.\n");
    }

    [Fact]
    public void Joining_keeps_a_repeated_bullet_once_within_a_section()
    {
        var joined = Consolidator.JoinBatches([
            "# F\n\n## Assumptions\n- The bank is online.\n- Cards only.\n",
            "# F\n\n## Assumptions\n- The bank is online.\n- Cash too.\n",
        ]);

        joined.Split('\n').Count(l => l == "- The bank is online.").Should().Be(1);
        joined.Should().Contain("- Cards only.").And.Contain("- Cash too.");
    }

    [Fact]
    public async Task Parallel_batches_are_joined_in_batch_order_whatever_order_they_finish_in()
    {
        // The first batch's reply arrives last; the joined file must still list its section first.
        var llm = new ByDocumentLlm(new()
        {
            ["BRD/a"] = ("## First\nA.\n", TimeSpan.FromMilliseconds(300)),
            ["BRD/b"] = ("## Second\nB.\n", TimeSpan.Zero),
        });
        var consolidator = new Consolidator(llm, "m", "rules", 1_000, maxParallel: 2);

        var result = await consolidator.RunAsync([Input("BRD/a", 400), Input("BRD/b", 400)], CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        llm.MaxInFlight.Should().Be(2, "both batches were sent at once");
        result.Documents!.Functional.IndexOf("## First", StringComparison.Ordinal)
            .Should().BeLessThan(result.Documents.Functional.IndexOf("## Second", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_batch_that_never_matches_the_format_fails_the_run_and_later_batches_are_not_sent()
    {
        var llm = new FakeLlmClient("no markers", "still no markers", Reply);
        var consolidator = new Consolidator(llm, "m", "rules", 1_000);

        var result = await consolidator.RunAsync([Input("BRD/a", 400), Input("BRD/b", 400)], CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        llm.CallCount.Should().Be(2, "two attempts for the first batch, and the second batch is never sent");
    }

    // Replies per document path, after a chosen delay, and records how many calls overlapped.
    private sealed class ByDocumentLlm(Dictionary<string, (string Section, TimeSpan Delay)> replies) : RequirementStories.Application.Generation.ILlmClient
    {
        private int _inFlight;
        public int MaxInFlight { get; private set; }

        public async Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)
        {
            var now = Interlocked.Increment(ref _inFlight);
            lock (this) MaxInFlight = Math.Max(MaxInFlight, now);
            try
            {
                var (section, delay) = replies.First(r => prompt.Contains($"path=\"{r.Key}\"", StringComparison.Ordinal)).Value;
                // Gives the other call time to start, so the overlap is observable.
                await Task.Delay(TimeSpan.FromMilliseconds(100) + delay, ct);
                return $"<<<FILE functional.md>>>\n# Functional\n\n{section}<<<FILE design.md>>>\n# Design\n\n## D\nd\n<<<END>>>";
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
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
