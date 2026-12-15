using FluentAssertions;
using RequirementStories.Infrastructure.Headless;

namespace RequirementStories.IntegrationTests;

// The prompt is never on the command line; write and shell tools are always switched off.
public class ClaudeCodeAgentArgsTests
{
    [Fact]
    public void Arguments_use_print_mode_text_output_and_no_write_or_shell_tools()
    {
        var args = ClaudeCodeAgent.BuildArguments();
        args.Should().StartWith(["-p", "--output-format", "text", "--disallowedTools"]);
        args.Should().Contain(["Bash", "Edit", "Write", "NotebookEdit"]);
    }

    [Fact]
    public void Arguments_switch_off_every_tool_mcp_server_skill_and_saved_session()
    {
        var args = ClaudeCodeAgent.BuildArguments().ToList();

        // --tools "" means no built-in tools at all: the untrusted page text cannot make the run read files or fetch URLs.
        args.IndexOf("--tools").Should().BeGreaterThan(-1);
        args[args.IndexOf("--tools") + 1].Should().BeEmpty();
        args.Should().Contain(["--strict-mcp-config", "--disable-slash-commands", "--no-session-persistence"]);
        args.Should().NotContain("--bare", "bare mode ignores the machine's OAuth login");
    }

    [Fact]
    public void Model_and_effort_are_passed_only_when_set()
    {
        ClaudeCodeAgent.BuildArguments().Should().NotContain("--model").And.NotContain("--effort");
        ClaudeCodeAgent.BuildArguments("", " ").Should().NotContain("--model").And.NotContain("--effort");

        var args = ClaudeCodeAgent.BuildArguments("sonnet", "low").ToList();
        args[args.IndexOf("--model") + 1].Should().Be("sonnet");
        args[args.IndexOf("--effort") + 1].Should().Be("low");
    }
}
