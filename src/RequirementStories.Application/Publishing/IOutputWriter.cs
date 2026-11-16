namespace RequirementStories.Application.Publishing;

// FR-OUT-01, FR-OUT-03, FR-OUT-04: a local write of rendered files under the output root.
public interface IOutputWriter
{
    Task<WriteResult> WriteAsync(IReadOnlyList<RenderedFile> files, string outputRoot, CancellationToken ct);
}

// Paths are relative to the output root. Unchanged files are listed but not touched.
public sealed record WriteResult(IReadOnlyList<string> Written, IReadOnlyList<string> Unchanged);
