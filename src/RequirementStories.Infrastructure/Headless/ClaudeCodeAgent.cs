using System.Diagnostics;
using RequirementStories.Application.Generation;

namespace RequirementStories.Infrastructure.Headless;

// Runs one prompt through Claude Code in print mode, using the login on this machine (no API key is read here).
// The prompt goes on stdin, so long source text does not hit the command-line length limit.
//
// The run is a pure text-in, text-out call, which keeps it fast and closed:
// - no tools at all (--tools ""), no MCP servers (--strict-mcp-config with no config), no skills or slash commands.
//   Page text is untrusted, so the model must not be able to read files or reach the network on its behalf.
// - an empty working folder per run, so no project CLAUDE.md, project settings or hooks are loaded.
// - no saved session on disk.
// - an optional model and effort level: a faster model writes the long spec noticeably sooner.
// --bare is not used: it ignores the machine's OAuth login, which these runs depend on.
public sealed class ClaudeCodeAgent(string exePath, TimeSpan timeout, string? model = null, string? effort = null) : IHeadlessAgent
{
    public static readonly string[] DisallowedTools = ["Bash", "Edit", "Write", "NotebookEdit"];

    public static IReadOnlyList<string> BuildArguments(string? model = null, string? effort = null)
    {
        List<string> args =
        [
            "-p", "--output-format", "text", "--disallowedTools", .. DisallowedTools,
            "--tools", "",
            "--strict-mcp-config",
            "--disable-slash-commands",
            "--no-session-persistence",
        ];
        if (!string.IsNullOrWhiteSpace(model))
            args.AddRange(["--model", model]);
        if (!string.IsNullOrWhiteSpace(effort))
            args.AddRange(["--effort", effort]);
        return args;
    }

    public async Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct)
    {
        var workingDirectory = Directory.CreateTempSubdirectory("reqstories-claude-").FullName;
        try
        {
            return await RunInAsync(workingDirectory, prompt, ct);
        }
        finally
        {
            try { Directory.Delete(workingDirectory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private async Task<HeadlessResult> RunInAsync(string workingDirectory, string prompt, CancellationToken ct)
    {
        var start = new ProcessStartInfo(exePath)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardInputEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var arg in BuildArguments(model, effort))
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Claude Code did not start");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(timeout);

        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(linked.Token);
            var stderr = process.StandardError.ReadToEndAsync(linked.Token);
            await process.StandardInput.WriteAsync(prompt.AsMemory(), linked.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(linked.Token);

            var text = await stdout;
            var error = await stderr;
            if (process.ExitCode != 0)
                return HeadlessResult.Failure($"Claude Code exited with code {process.ExitCode}: {Trim(error)}");
            return string.IsNullOrWhiteSpace(text)
                ? HeadlessResult.Failure("Claude Code returned no text")
                : HeadlessResult.Success(text);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Kill(process);
            return HeadlessResult.Failure($"Claude Code did not finish within {timeout.TotalMinutes:0} minutes");
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
    }

    // Keeps the reason short: stderr can be long, and it must never echo page text.
    private static string Trim(string error)
    {
        var line = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        return line.Length > 200 ? line[..200] : line;
    }
}
