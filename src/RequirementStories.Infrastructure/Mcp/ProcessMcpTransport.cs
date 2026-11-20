using System.Diagnostics;
using System.Text;

namespace RequirementStories.Infrastructure;

// FR-SRC-08, FR-CFG-02: starts the MCP server as a child process. The environment is inherited, so the
// token in CONFLUENCE_API_TOKEN reaches the server without being written to any file or log.
// Stderr is drained and discarded, because a server may print secrets there.
public sealed class ProcessMcpTransport(string fileName, IReadOnlyList<string> args) : IMcpTransport
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private readonly Process _process = Start(fileName, args);

    public async Task SendLineAsync(string json, CancellationToken ct)
    {
        await _process.StandardInput.WriteLineAsync(json.AsMemory(), ct);
        await _process.StandardInput.FlushAsync(ct);
    }

    public Task<string?> ReadLineAsync(CancellationToken ct) => _process.StandardOutput.ReadLineAsync(ct).AsTask();

    // Review focus 4: dispose kills the whole process tree, so a hung or faulted server cannot outlive the client.
    public ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
                _process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // The process has already exited.
        }
        _process.Dispose();
        return ValueTask.CompletedTask;
    }

    private static Process Start(string fileName, IReadOnlyList<string> args)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardInputEncoding = Utf8NoBom,
            StandardOutputEncoding = Utf8NoBom,
        };
        foreach (var arg in args)
            startInfo.ArgumentList.Add(arg);

        var process = Process.Start(startInfo) ?? throw new InvalidOperationException("could not start the MCP server");
        _ = process.StandardError.ReadToEndAsync();
        return process;
    }
}
