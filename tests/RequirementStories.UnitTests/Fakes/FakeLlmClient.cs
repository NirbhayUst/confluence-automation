using RequirementStories.Application.Generation;

namespace RequirementStories.UnitTests.Fakes;

// Deterministic stand-in for the LLM (SPEC 13: LLM calls are replaced by a fake in CI).
public sealed class FakeLlmClient(params string[] responses) : ILlmClient
{
    private readonly Queue<string> _responses = new(responses);

    public List<string> Prompts { get; } = [];
    public int CallCount => Prompts.Count;

    public Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)
    {
        Prompts.Add(prompt);
        var next = _responses.Count > 0 ? _responses.Dequeue() : "not json";
        return Task.FromResult(next);
    }
}
