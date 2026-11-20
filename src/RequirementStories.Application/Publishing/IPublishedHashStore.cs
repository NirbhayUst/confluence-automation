namespace RequirementStories.Application.Publishing;

// FR-TRC-02: the hash last written for each source. A run compares it with the current hash to classify
// New, Changed, or Unchanged (ChangeDetector), so unchanged pages cause no LLM call and no file change (FR-AUT-03).
public interface IPublishedHashStore
{
    Task<string?> GetHashAsync(string sourceId, CancellationToken ct);
    Task SetAsync(string sourceId, string contentHash, string path, CancellationToken ct);
}
