namespace RequirementStories.Application.Generation;

// One headless model run. The implementation is Claude Code in print mode (Infrastructure).
public interface IHeadlessAgent
{
    Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct);
}

public sealed record HeadlessResult(bool Ok, string Text, string? Reason)
{
    public static HeadlessResult Success(string text) => new(true, text, null);
    public static HeadlessResult Failure(string reason) => new(false, string.Empty, reason);
}

public sealed record GeneratorResult(string Generator, bool Saved, string? Path, string? Reason);

// Runs the three generators in order for one source page. Each output is saved only if it passes the template check.
// One generator failing does not stop the others. onStarted and onFinished report progress as each generator moves on.
public static class RequirementDocRun
{
    public static async Task<IReadOnlyList<GeneratorResult>> ExecuteAsync(
        string pageTitle,
        string sourceUrl,
        string sourceText,
        string outputFolder,
        IHeadlessAgent agent,
        CancellationToken ct,
        Action<string>? onStarted = null,
        Action<GeneratorResult>? onFinished = null)
    {
        var slug = Slug(pageTitle);
        var results = new List<GeneratorResult>();

        void Finish(GeneratorResult result)
        {
            results.Add(result);
            onFinished?.Invoke(result);
        }

        foreach (var generator in RequirementDocPrompts.Generators)
        {
            onStarted?.Invoke(generator);
            var prompt = RequirementDocPrompts.Build(generator, pageTitle, sourceUrl, sourceText);
            try
            {
                var run = await agent.RunAsync(prompt, ct);
                if (!run.Ok)
                {
                    Finish(new GeneratorResult(generator, false, null, run.Reason ?? "the run failed"));
                    continue;
                }

                var problems = RequirementDocTemplate.Validate(run.Text);
                if (problems.Count > 0)
                {
                    Finish(new GeneratorResult(generator, false, null, "output did not match the template: " + string.Join("; ", problems)));
                    continue;
                }

                var folder = Path.Combine(outputFolder, generator);
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, slug + "-requirements.md");
                await File.WriteAllTextAsync(path, run.Text.Trim() + "\n", ct);
                Finish(new GeneratorResult(generator, true, path, null));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                Finish(new GeneratorResult(generator, false, null, "unexpected error: " + e.GetType().Name));
            }
        }

        return results;
    }

    // Lower-case words joined by hyphens, so the file name follows the page title.
    public static string Slug(string title)
    {
        var chars = title.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--", StringComparison.Ordinal))
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        slug = slug.Trim('-');
        return slug.Length == 0 ? "page" : slug;
    }
}
