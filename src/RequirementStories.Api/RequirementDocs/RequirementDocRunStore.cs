using System.Collections.Concurrent;

namespace RequirementStories.Api.RequirementDocs;

// One generator's state in a run: Waiting, Running, Saved or Failed.
public sealed record GeneratorProgress(string Generator, string State, string? Path, string? Reason);

// Status of one "generate from all three" click. Held in memory for the life of the process.
public sealed class RequirementDocStatus
{
    private readonly object _lock = new();
    private List<GeneratorProgress> _generators = [];

    public volatile string Status = "Running";
    public volatile string? FailureReason;

    public IReadOnlyList<GeneratorProgress> Generators
    {
        get { lock (_lock) return _generators.ToList(); }
    }

    public void SetGenerators(IEnumerable<GeneratorProgress> generators)
    {
        lock (_lock) _generators = generators.ToList();
    }

    // Replaces the entry for one generator, keeping the order of the three.
    public void Update(GeneratorProgress progress)
    {
        lock (_lock)
        {
            var index = _generators.FindIndex(g => g.Generator == progress.Generator);
            if (index >= 0) _generators[index] = progress;
        }
    }
}

public sealed class RequirementDocRunStore
{
    private readonly ConcurrentDictionary<string, RequirementDocStatus> _runs = new(StringComparer.Ordinal);

    public string Create(IEnumerable<string> generators)
    {
        var id = Guid.NewGuid().ToString("N");
        var status = new RequirementDocStatus();
        status.SetGenerators(generators.Select(g => new GeneratorProgress(g, "Waiting", null, null)));
        _runs[id] = status;
        return id;
    }

    public RequirementDocStatus? Get(string id) => _runs.GetValueOrDefault(id);
}
