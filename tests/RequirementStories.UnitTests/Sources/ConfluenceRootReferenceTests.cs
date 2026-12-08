using FluentAssertions;
using RequirementStories.Application.Sources;

namespace RequirementStories.UnitTests.Sources;

// FR-SRC-10: the root folder must come from a full URL on the configured host.
public class ConfluenceRootReferenceTests
{
    private const string Host = "ust-team-sdd.atlassian.net";

    [Fact]
    public void Folder_url_gives_space_and_folder_id()
    {
        const string url = "https://ust-team-sdd.atlassian.net/wiki/spaces/~712020/folder/2064385/CashPayment";

        ConfluenceRootReference.TryParse(url, Host, out var reference).Should().BeTrue();

        reference.Should().Be(new ConfluenceRootReference("~712020", "2064385"));
    }

    [Fact]
    public void Page_url_is_accepted_as_a_root_too()
    {
        ConfluenceRootReference.TryParse("https://ust-team-sdd.atlassian.net/wiki/spaces/DEMO/pages/123/Title", Host, out var reference)
            .Should().BeTrue();

        reference!.RootId.Should().Be("123");
    }

    [Theory]
    [InlineData("https://other.example.com/wiki/spaces/DEMO/folder/1")]
    [InlineData("http://ust-team-sdd.atlassian.net/wiki/spaces/DEMO/folder/1")]
    [InlineData("https://ust-team-sdd.atlassian.net/wiki/spaces/DEMO/blog/1")]
    [InlineData("https://ust-team-sdd.atlassian.net/wiki/spaces/DEMO/folder/abc")]
    [InlineData("2064385")]
    [InlineData("")]
    public void Anything_else_is_rejected(string url) =>
        ConfluenceRootReference.TryParse(url, Host, out _).Should().BeFalse();
}
