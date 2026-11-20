namespace RequirementStories.Domain;

// FR-GEN-02: MoSCoW priority of a story.
public enum Priority
{
    Must,
    Should,
    Could,
}

// FR-GEN-05, A7: how a source is split into stories.
public enum Granularity
{
    PerRequirementHeading,
    PerFeature,
}

// FR-GEN-02: one user story with its acceptance criteria and traceability.
public sealed record UserStory(
    string Id,
    string Title,
    string Role,
    string Capability,
    string Benefit,
    Priority Priority,
    IReadOnlyList<string> AcceptanceCriteria,
    IReadOnlyList<string> Assumptions,
    IReadOnlyList<string> OpenQuestions,
    IReadOnlyList<string> SourceReferences);

// FR-GEN-01, FR-GEN-07: all stories generated from one source item, with the settings that produced them.
public sealed record StorySet(
    string SourceId,
    string Summary,
    IReadOnlyList<UserStory> Stories,
    string Model,
    string TemplateVersion,
    Granularity Granularity,
    // FR-GEN-10: summary key points and open questions (v0.9). Null for story sets.
    IReadOnlyList<string>? KeyPoints = null,
    IReadOnlyList<string>? OpenQuestions = null);
