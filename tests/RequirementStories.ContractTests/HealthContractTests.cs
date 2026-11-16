using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RequirementStories.ContractTests;

// NFR-08 / SPEC 8.7: /health is unversioned and returns a status document.
public class HealthContractTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HealthContractTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Health_body_reports_status()
    {
        using var client = _factory.CreateClient();
        var body = await client.GetFromJsonAsync<Dictionary<string, string>>("/health");
        body.Should().NotBeNull();
        body!["status"].Should().Be("Healthy");
    }
}
