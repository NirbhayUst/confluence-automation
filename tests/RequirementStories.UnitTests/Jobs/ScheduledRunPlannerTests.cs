using FluentAssertions;
using RequirementStories.Application.Jobs;

namespace RequirementStories.UnitTests.Jobs;

// FR-AUT-03, FR-TRC-02: a scheduled run processes only pages that are New or Changed.
public class ScheduledRunPlannerTests
{
    [Fact]
    public void Planner_selects_new_and_changed_only()
    {
        var listed = new[] { "a", "b", "c" };
        var current = new Dictionary<string, string> { ["a"] = "h1", ["b"] = "h2", ["c"] = "h3" };
        var last = new Dictionary<string, string?> { ["a"] = "h1", ["b"] = "old" };

        var planned = ScheduledRunPlanner.PagesToRun(listed, current, last);

        planned.Should().Equal("b", "c");
    }

    [Fact]
    public void Planner_returns_empty_when_nothing_changed()
    {
        var listed = new[] { "a", "b" };
        var current = new Dictionary<string, string> { ["a"] = "h1", ["b"] = "h2" };
        var last = new Dictionary<string, string?> { ["a"] = "h1", ["b"] = "h2" };

        ScheduledRunPlanner.PagesToRun(listed, current, last).Should().BeEmpty();
    }

    [Fact]
    public void Planner_skips_pages_that_failed_to_fetch()
    {
        var listed = new[] { "a", "b" };
        var current = new Dictionary<string, string> { ["a"] = "h1" };
        var last = new Dictionary<string, string?>();

        var planned = ScheduledRunPlanner.PagesToRun(listed, current, last);

        planned.Should().Equal("a");
    }
}
