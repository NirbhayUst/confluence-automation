using RequirementStories.Api.Settings;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Publishing;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;

namespace RequirementStories.Api.Jobs;

// FR-AUT-02: one wiring for every run. Scheduled runs and API runs build the same JobRunner; only the source differs.
public sealed class JobRunnerFactory(
    ISensitiveDataScanner scanner,
    IStoryGenerator generator,
    IMarkdownRenderer renderer,
    IBrainPublisher publisher,
    IOutputWriter writer,
    IJobStore store,
    RuntimeSettings runtime)
{
    public JobRunner Create(IRequirementSource source) => new(
        source, scanner, generator, renderer, publisher, writer, store,
        Path.GetFullPath(runtime.Current.OutputRoot));
}
