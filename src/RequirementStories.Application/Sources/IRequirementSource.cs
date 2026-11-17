namespace RequirementStories.Application.Sources;

// FR-SRC-06: the connector seam. Adding a source must not change parser, generator, renderer, or publisher code.
public interface IRequirementSource
{
    string Kind { get; }
    Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery query, CancellationToken ct);
    Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct);
}
