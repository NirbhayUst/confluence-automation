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
}
