using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RequirementStories.Application.Generation;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-GEN-01, FR-GEN-09, A24: the summary generator over the local model is the only story generator wired.
public class GeneratorWiringTests
{
    [Fact]
    public void Story_generator_resolves_to_summary_generator_over_ollama_only()
    {
        using var factory = new WebApplicationFactory<Program>();

        factory.Services.GetRequiredService<IStoryGenerator>().Should().BeOfType<SummaryGenerator>();
        factory.Services.GetRequiredService<ILlmClient>().Should().BeOfType<OllamaLlmClient>();
    }
}
