using FluentAssertions;
using RequirementStories.Domain;

namespace RequirementStories.UnitTests;

// FR-JOB-01, FR-JOB-03: job status moves only along allowed transitions; cancellation is allowed only while Queued or Generating.
public class JobStatusTransitionsTests
{
    [Fact]
    public void Illegal_transition_is_rejected()
    {
        var act = () => JobStatusTransitions.Transition(JobStatus.Published, JobStatus.Generating);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Happy_path_is_allowed_in_order()
    {
        var path = new[] { JobStatus.Queued, JobStatus.Parsing, JobStatus.Generating, JobStatus.Publishing, JobStatus.Published };

        for (var i = 0; i < path.Length - 1; i++)
            JobStatusTransitions.CanTransition(path[i], path[i + 1]).Should().BeTrue();
    }

    [Theory]
    [InlineData(JobStatus.Queued)]
    [InlineData(JobStatus.Generating)]
    public void Cancel_is_allowed_while_queued_or_generating(JobStatus from) =>
        JobStatusTransitions.CanTransition(from, JobStatus.Cancelled).Should().BeTrue();

    [Theory]
    [InlineData(JobStatus.Parsing)]
    [InlineData(JobStatus.Publishing)]
    public void Cancel_is_refused_once_parsing_or_publishing(JobStatus from) =>
        JobStatusTransitions.CanTransition(from, JobStatus.Cancelled).Should().BeFalse();
}
