using FluentAssertions;
using RequirementStories.Application.Spec;

namespace RequirementStories.UnitTests.Spec;

// The spec layout check: one title, then the required level-2 headings in order.
public class SpecValidatorTests
{
    private static string Spec(params string[] headings) =>
        "# Spec\n\n" + string.Join("\n\n", headings.Select(h => $"## {h}\nText."));

    private static readonly string[] All =
    [
        "Overview", "User Scenarios & Testing", "Requirements", "Non-Functional Requirements",
        "Assumptions", "Open Questions", "Success Criteria",
    ];

    [Fact]
    public void Spec_with_all_headings_in_order_passes()
    {
        SpecValidator.Validate(Spec(All)).Should().BeEmpty();
    }

    [Fact]
    public void Missing_heading_is_reported_by_name()
    {
        var problems = SpecValidator.Validate(Spec(All.Where(h => h != "Open Questions").ToArray()));

        problems.Should().ContainSingle().Which.Should().Contain("Open Questions");
    }

    [Fact]
    public void Headings_out_of_order_fail()
    {
        var swapped = All.ToArray();
        (swapped[0], swapped[2]) = (swapped[2], swapped[0]);

        SpecValidator.Validate(Spec(swapped)).Should().NotBeEmpty();
    }

    [Fact]
    public void Spec_without_level_one_title_fails()
    {
        var text = string.Join("\n\n", All.Select(h => $"## {h}\nText."));

        SpecValidator.Validate(text).Should().Contain(p => p.Contains("title"));
    }
}
