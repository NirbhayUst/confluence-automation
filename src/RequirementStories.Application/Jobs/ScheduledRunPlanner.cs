namespace RequirementStories.Application.Jobs;

// FR-AUT-03, FR-TRC-02: a scheduled run processes only the pages that are New or Changed since they were last written.
// Ruling (Task 8): takes the listed ids and two lookups instead of the plan's descriptor and callback signature, because
// the decision needs only the ids and the hashes. Pages whose body could not be read are skipped, not failed.
public static class ScheduledRunPlanner
{
    public static IReadOnlyList<string> PagesToRun(
        IReadOnlyList<string> listedIds,
        IReadOnlyDictionary<string, string> currentHashes,
        IReadOnlyDictionary<string, string?> lastHashes)
    {
        var planned = new List<string>();
        foreach (var id in listedIds)
        {
            if (!currentHashes.TryGetValue(id, out var current))
                continue;

            lastHashes.TryGetValue(id, out var last);
            var status = ChangeDetector.Classify(last, current);
            if (status is ChangeStatus.New or ChangeStatus.Changed)
                planned.Add(id);
        }
        return planned;
    }
}
