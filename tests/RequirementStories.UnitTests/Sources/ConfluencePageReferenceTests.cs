using FluentAssertions;
using RequirementStories.Application.Sources;

namespace RequirementStories.UnitTests.Sources;

// FR-SRC-10: only a full Confluence page URL on the configured host is accepted.
public class ConfluencePageReferenceTests
{
    private const string Host = "example.invalid";

    [Fact]
    public void Parses_space_key_and_page_id_from_full_url()
    {
        var ok = ConfluencePageReference.TryParse("https://example.invalid/wiki/spaces/DEMO/pages/123/Some+Title", Host, out var reference);

        ok.Should().BeTrue();
        reference.Should().Be(new ConfluencePageReference("DEMO", "123"));
    }

    [Fact]
    public void Accepts_personal_space_key_starting_with_tilde()
    {
        var ok = ConfluencePageReference.TryParse("https://example.invalid/wiki/spaces/~abc123/pages/9", Host, out var reference);

        ok.Should().BeTrue();
        reference!.SpaceKey.Should().Be("~abc123");
    }

    [Fact]
    public void Rejects_bare_page_id()
    {
        ConfluencePageReference.TryParse("123", Host, out _).Should().BeFalse();
    }

    [Fact]
    public void Rejects_short_link()
    {
        ConfluencePageReference.TryParse("https://example.invalid/wiki/x/N4CIO", Host, out _).Should().BeFalse();
    }

    [Fact]
    public void Rejects_host_other_than_configured_confluence_host()
    {
        ConfluencePageReference.TryParse("https://evil.invalid/wiki/spaces/DEMO/pages/1", Host, out _).Should().BeFalse();
    }

    [Fact]
    public void Rejects_plain_http()
    {
        ConfluencePageReference.TryParse("http://example.invalid/wiki/spaces/DEMO/pages/1", Host, out _).Should().BeFalse();
    }
}
