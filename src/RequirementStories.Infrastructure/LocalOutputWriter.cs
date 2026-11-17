using System.Text;
using RequirementStories.Application.Publishing;

namespace RequirementStories.Infrastructure;

// FR-OUT-01, FR-OUT-03, FR-OUT-04.
// 1. Plan: a file whose bytes already match is unchanged and is not written (FR-OUT-04).
// 2. Stage: every changed file is written into a sibling staging folder. Any failure deletes the staging folder and rethrows,
//    so the output root is untouched (FR-OUT-03).
// 3. Commit: staged files are moved into place. Files they replace are kept in a backup folder and restored if a move fails.
public sealed class LocalOutputWriter : IOutputWriter
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public async Task<WriteResult> WriteAsync(IReadOnlyList<RenderedFile> files, string outputRoot, CancellationToken ct)
    {
        var root = Path.GetFullPath(outputRoot);
        Directory.CreateDirectory(root);

        var written = new List<string>();
        var unchanged = new List<string>();
        var pending = new List<(RenderedFile File, string Target)>();

        foreach (var file in files)
        {
            var target = ResolveInside(root, file.RelativePath);
            var bytes = Utf8NoBom.GetBytes(file.Content);
            if (System.IO.File.Exists(target) && (await System.IO.File.ReadAllBytesAsync(target, ct)).AsSpan().SequenceEqual(bytes))
            {
                unchanged.Add(file.RelativePath);
                continue;
            }
            pending.Add((file, target));
        }

        if (pending.Count == 0)
            return new WriteResult(written, unchanged);

        var stage = Path.Combine(Path.GetDirectoryName(root)!, ".stage-" + Guid.NewGuid().ToString("N"));
        var backup = Path.Combine(Path.GetDirectoryName(root)!, ".backup-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Stage
            var staged = new List<(string StagedPath, string Target, RenderedFile File)>();
            foreach (var (file, target) in pending)
            {
                ct.ThrowIfCancellationRequested();
                var stagedPath = ResolveInside(stage, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(stagedPath)!);
                await System.IO.File.WriteAllBytesAsync(stagedPath, Utf8NoBom.GetBytes(file.Content), ct);
                staged.Add((stagedPath, target, file));
            }

            // Commit with rollback
            var moved = new List<(string Target, string? Backup)>();
            try
            {
                foreach (var (stagedPath, target, file) in staged)
                {
                    string? backupPath = null;
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    if (System.IO.File.Exists(target))
                    {
                        backupPath = ResolveInside(backup, file.RelativePath);
                        Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                        System.IO.File.Move(target, backupPath, overwrite: true);
                    }
                    System.IO.File.Move(stagedPath, target, overwrite: true);
                    moved.Add((target, backupPath));
                    written.Add(file.RelativePath);
                }
            }
            catch
            {
                foreach (var (target, backupPath) in moved)
                {
                    System.IO.File.Delete(target);
                    if (backupPath is not null)
                        System.IO.File.Move(backupPath, target, overwrite: true);
                }
                written.Clear();
                throw;
            }
        }
        finally
        {
            DeleteQuietly(stage);
            DeleteQuietly(backup);
        }

        return new WriteResult(written, unchanged);
    }

    // Rejects absolute paths and anything that climbs out of the base folder.
    private static string ResolveInside(string baseFolder, string relativePath)
    {
        if (Path.IsPathRooted(relativePath) || relativePath.Split('/', '\\').Contains(".."))
            throw new ArgumentException("path must stay inside the output folder", nameof(relativePath));

        var full = Path.GetFullPath(Path.Combine(baseFolder, relativePath));
        var prefix = Path.TrimEndingDirectorySeparator(baseFolder) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("path must stay inside the output folder", nameof(relativePath));
        return full;
    }

    private static void DeleteQuietly(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
            // Leftover staging folders are scratch; they are not part of the output.
        }
    }
}
