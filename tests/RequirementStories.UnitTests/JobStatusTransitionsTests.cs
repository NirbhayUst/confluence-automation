using FluentAssertions;
using RequirementStories.Domain;

namespace RequirementStories.UnitTests;

// A job moves only forward: Queued, Parsing, Generating, Publishing, then Published or Failed.
public class JobStatusTransitionsTests
{
    [Fact]
    public void Happy_path_is_allowed_in_order()
    {
        var path = new[] { JobStatus.Queued, JobStatus.Parsing, JobStatus.Generating, JobStatus.Publishing, JobStatus.Published };

        for (var i = 0; i < path.Length - 1; i++)
            JobStatusTransitions.CanTransition(path[i], path[i + 1]).Should().BeTrue();
    }

    [Theory]
    [InlineData(JobStatus.Queued)]
    [InlineData(JobStatus.Parsing)]
    [InlineData(JobStatus.Generating)]
    [InlineData(JobStatus.Publishing)]
    public void Any_inflight_status_can_fail(JobStatus from) =>
        JobStatusTransitions.CanTransition(from, JobStatus.Failed).Should().BeTrue();

    [Fact]
    public void Published_cannot_go_back_to_generating()
    {
        var act = () => JobStatusTransitions.Transition(JobStatus.Published, JobStatus.Generating);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Failed_is_terminal()
    {
        JobStatusTransitions.CanTransition(JobStatus.Failed, JobStatus.Published).Should().BeFalse();
    }
}
