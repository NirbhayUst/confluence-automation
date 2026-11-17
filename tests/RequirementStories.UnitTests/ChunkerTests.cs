using FluentAssertions;
using RequirementStories.Application.Sources;

namespace RequirementStories.UnitTests;

// FR-PRS-03: chunks never exceed the budget; splits happen at section boundaries first.
public class ChunkerTests
{
    private const int Budget = 60_000;

    [Fact]
    public void Chunks_stay_within_budget_and_keep_sections_whole()
    {
        var sections = Enumerable.Range(1, 30)
            .Select(i => new Section($"Req {i}", new string('x', 5_000)))
            .ToList();

        var chunks = Normalizer.Chunk(Item(sections), Budget);

        chunks.Should().OnlyContain(c => c.Length <= Budget);
        chunks.Count.Should().BeGreaterThan(1);
        for (var i = 1; i <= 30; i++)
            chunks.Should().Contain(c => c.Contains($"Req {i}\n"), "each section appears in some chunk");
    }

    [Fact]
    public void Oversized_section_is_split_at_sentences()
    {
        var text = string.Concat(Enumerable.Range(1, 15_000).Select(i => $"Sentence {i}. "));

        var chunks = Normalizer.Chunk(Item([new Section("Big", text)]), Budget);

        chunks.Should().OnlyContain(c => c.Length <= Budget);
        chunks.Count.Should().BeGreaterThan(1);
        foreach (var c in chunks.Take(chunks.Count - 1))
            c.TrimEnd().Should().EndWith(".", "splits happen at sentence ends");
    }

    private static SourceItem Item(IReadOnlyList<Section> sections) =>
        new("id", "t", "local", "loc", "hash", "", sections, 0, DateTimeOffset.UnixEpoch);
}
