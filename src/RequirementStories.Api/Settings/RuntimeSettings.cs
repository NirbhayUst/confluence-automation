namespace RequirementStories.Api.Settings;

// FR-CFG-01: the settings the API reads and writes. Changes last for this process only; persisting them is a later step (gap, see ledger).
public sealed class RuntimeSettings(AppSettings initial)
{
    private AppSettings _current = initial;

    public AppSettings Current => _current;

    public void Replace(AppSettings next) => _current = next;
}
