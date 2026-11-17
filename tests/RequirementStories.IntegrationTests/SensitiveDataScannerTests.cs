using FluentAssertions;
using RequirementStories.Application.Security;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-SEC-01: sensitive identifiers block a document; the matched value is never returned or stored.
public class SensitiveDataScannerTests
{
    private readonly ISensitiveDataScanner _scanner = new RegexSensitiveDataScanner();

    [Fact]
    public void Detects_card_number_split_across_chunk_boundary()
    {
        var text = new string('a', 59_990) + "4111 1111 1111 1111" + "tail";

        var result = _scanner.Scan(text, chunkSize: 60_000);

        result.Blocked.Should().BeTrue();
        result.Findings.Should().ContainSingle(f => f.Type == "CreditCard");
    }

    [Fact]
    public void Finding_contains_no_matched_value()
    {
        var names = typeof(Finding).GetProperties().Select(p => p.Name);
        names.Should().NotContain(n => n.Contains("Value") || n.Contains("Match") || n.Contains("Text"));
    }

    [Fact]
    public void Detects_ssn_and_pan()
    {
        var result = _scanner.Scan("Applicant SSN 123-45-6789 and PAN ABCDE1234F on file.");

        result.Findings.Select(f => f.Type).Should().Contain(new[] { "SSN", "PAN" });
    }

    [Fact]
    public void Finding_reports_section_and_line()
    {
        var result = _scanner.Scan("# Login\nUsers sign in.\n4111 1111 1111 1111\n");

        var finding = result.Findings.Should().ContainSingle(f => f.Type == "CreditCard").Subject;
        finding.Section.Should().Be("Login");
        finding.Line.Should().Be(3);
    }

    [Fact]
    public void Version_numbers_and_dates_are_not_flagged()
    {
        var result = _scanner.Scan("Release 1.2.3 published 2026-11-16 by the team.");

        result.Blocked.Should().BeFalse();
        result.Findings.Should().BeEmpty();
    }
}
