using System.Diagnostics;
using RequirementStories.Application.Generation;

namespace RequirementStories.Infrastructure.Headless;

// Runs one prompt through Claude Code in print mode, using the login on this machine (no API key is read here).
// The prompt goes on stdin, so long source text does not hit the command-line length limit. Write and shell tools are
// switched off: the model returns text and the application writes the file.
public sealed class ClaudeCodeAgent(string exePath, string workingDirectory, TimeSpan timeout) : IHeadlessAgent
{
    public static readonly string[] DisallowedTools = ["Bash", "Edit", "Write", "NotebookEdit"];

    public static IReadOnlyList<string> BuildArguments() =>
        ["-p", "--output-format", "text", "--disallowedTools", .. DisallowedTools];

    public async Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct)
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
        foreach (var arg in BuildArguments())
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
