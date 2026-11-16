using FluentAssertions;
using RequirementStories.Application.Jobs;

namespace RequirementStories.UnitTests;

// FR-TRC-02, FR-TRC-03: each source is New, Changed, Unchanged, or Removed; removed sources get a note and are never deleted.
public class ChangeDetectorTests
{
    [Fact]
    public void Source_never_published_is_new()
    {
        ChangeDetector.Classify(lastPublishedHash: null, currentHash: "h1").Should().Be(ChangeStatus.New);
    }

    [Fact]
    public void Same_hash_is_unchanged()
    {
        ChangeDetector.Classify(lastPublishedHash: "h1", currentHash: "h1").Should().Be(ChangeStatus.Unchanged);
    }

    [Fact]
    public void Different_hash_is_changed()
    {
        ChangeDetector.Classify(lastPublishedHash: "h1", currentHash: "h2").Should().Be(ChangeStatus.Changed);
    }

    [Fact]
    public void Published_source_that_disappeared_is_removed()
    {
        ChangeDetector.Classify(lastPublishedHash: "h1", currentHash: null).Should().Be(ChangeStatus.Removed);
    }

    [Fact]
    public void Removed_file_gets_a_deprecation_note_and_is_not_dropped()
    {
        const string original = "---\nstatus: published\n---\n\n# Login\n\nBody.\n";

        var updated = Deprecation.Apply(original);

        updated.Should().Contain("status: deprecated");
        updated.Should().Contain("> Deprecated:");
        updated.Should().Contain("Body.");
        Deprecation.Apply(updated).Should().Be(updated, "applying twice changes nothing");
    }
}
