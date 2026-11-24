using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RequirementStories.Application.Generation;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-GEN-01, FR-GEN-09, A24: the summary generator over the LLM client is the only story generator wired.
public class GeneratorWiringTests
{
    [Fact]
    public void Story_generator_resolves_to_summary_generator_over_groq_only()
    {
        using var factory = new WebApplicationFactory<Program>();

        factory.Services.GetRequiredService<IStoryGenerator>().Should().BeOfType<SummaryGenerator>();
        factory.Services.GetRequiredService<ILlmClient>().Should().BeOfType<GroqLlmClient>();
    }

    // FR-SEC-03: the API key is sent with every request, so a plain http endpoint is refused at startup.
    [Fact]
    public void Non_https_llm_base_url_is_refused()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseSetting("App:LlmBaseUrl", "http://llm.example.test/v1"));

        var act = () => factory.Services.GetRequiredService<ILlmClient>();

        act.Should().Throw<InvalidOperationException>().WithMessage("*https*");
    }
}
