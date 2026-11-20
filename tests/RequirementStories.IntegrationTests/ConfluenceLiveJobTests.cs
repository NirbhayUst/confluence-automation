using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RequirementStories.Api.Jobs;
using RequirementStories.Api.Settings;
using RequirementStories.Infrastructure;
using RequirementStories.Application.Generation;

namespace RequirementStories.IntegrationTests;

// FR-AUT-03, FR-SEC-01, FR-SRC-10, FR-GEN-10, scenarios 1, 2, 9, 11 and review focus 1 to 6, end to end with fakes.
// Synthetic page text and space keys only. Each test gets its own output folder and database.
public class ConfluenceLiveJobTests
{
    private const string Summary = """{"summary":"Users sign in.","keyPoints":["Sign in"],"openQuestions":[]}""";
    private const string PageUrl = "https://example.invalid/wiki/spaces/DEMO/pages/1/Login";

    [Fact]
    public async Task Small_page_is_summarised_from_storage_text()
    {
        var llm = new CapturingLlm(Summary);
        using var host = new Host(new FakeMcp(Page("1", "<p>Users sign in.</p>")), llm);

        await host.PostSummary(PageUrl);

        llm.Prompts.Should().ContainSingle().Which.Should().Contain("<p>Users sign in.</p>");
    }

    [Fact]
    public async Task Large_page_is_summarised_from_markdown()
    {
        var big = "<p>" + new string('x', 20_001) + "</p>";
        var mcp = new FakeMcp(Page("1", big));
        mcp.Markdown["1"] = "# Login\n\nMarkdown text for the summary.";
        var llm = new CapturingLlm(Summary);
        using var host = new Host(mcp, llm);

        await host.PostSummary(PageUrl);

        var prompt = llm.Prompts.Should().ContainSingle().Subject;
        prompt.Should().Contain("Markdown text for the summary.");
        prompt.Should().NotContain("<p>xxxx");
    }

    [Fact]
    public async Task Llm_job_writes_summary_file_for_confluence_page()
    {
        using var host = new Host(new FakeMcp(Page("1", "<p>Users sign in.</p>")), new CapturingLlm(Summary));

        await host.PostSummary(PageUrl);

        var file = host.OnlyMarkdownFile();
        file.Should().Contain("source_location: \"" + PageUrl + "\"");
        file.Should().Contain("generated_by: \"llama-3.3-70b-versatile\"");
        file.Should().Contain("## Summary");
        file.Should().Contain("## Key Points");
        file.Should().Contain("## Open Questions");
    }

    [Fact]
    public async Task No_user_story_sections_in_output()
    {
        using var host = new Host(new FakeMcp(Page("1", "<p>Users sign in.</p>")), new CapturingLlm(Summary));

        await host.PostSummary(PageUrl);

        var file = host.OnlyMarkdownFile();
        file.Should().NotContain("### US-");
        file.Should().NotContain("## User Stories");
    }

    [Fact]
    public async Task Llm_unavailable_marks_items_failed_and_writes_nothing()
    {
        using var host = new Host(new FakeMcp(Page("1", "<p>Users sign in.</p>")), new CapturingLlm(fail: true));

        var body = await host.PostSummaryBody(PageUrl);

        body.Should().Contain("Failed");
        host.MarkdownFiles().Should().BeEmpty();
    }

    [Fact]
    public async Task Card_number_in_page_blocks_item_with_zero_llm_calls_and_no_value_in_output()
    {
        var llm = new CapturingLlm(Summary);
        using var host = new Host(new FakeMcp(Page("1", "<p>Card 4111111111111111 on file.</p>")), llm);

        var body = await host.PostSummaryBody(PageUrl);

        llm.CallCount.Should().Be(0);
        host.MarkdownFiles().Should().BeEmpty();
        body.Should().NotContain("4111111111111111");
    }

    [Fact]
    public async Task Card_number_inside_macro_blocks_item()
    {
        var macro = "<ac:structured-macro ac:name=\"info\"><ac:rich-text-body><p>4111111111111111</p></ac:rich-text-body></ac:structured-macro>";
        var llm = new CapturingLlm(Summary);
        using var host = new Host(new FakeMcp(Page("1", macro)), llm);

        await host.PostSummary(PageUrl);

        llm.CallCount.Should().Be(0);
        host.MarkdownFiles().Should().BeEmpty();
    }

    [Fact]
    public async Task Title_with_slash_and_unicode_gives_safe_ascii_file_name()
    {
        var page = Page("1", "<p>Users sign in.</p>") with { Title = "Résumé ../../escape / login" };
        using var host = new Host(new FakeMcp(page), new CapturingLlm(Summary));

        await host.PostSummary(PageUrl);

        var files = host.MarkdownFiles();
        files.Should().ContainSingle();
        var fullPath = Path.GetFullPath(files[0]);
        fullPath.Should().StartWith(Path.GetFullPath(host.Output));
        Path.GetFileName(files[0]).Should().MatchRegex("^[a-z0-9-]+--[0-9a-f]{8}\\.md$");
    }

    [Fact]
    public async Task Second_scheduled_run_on_unchanged_space_makes_no_llm_call_and_no_file_change()
    {
        var llm = new CapturingLlm(Summary);
        using var host = new Host(new FakeMcp(Page("1", "<p>Users sign in.</p>")), llm);
        var runner = host.Services.GetRequiredService<ScheduledRunner>();
        var schedule = new ScheduleSettings("pm-daily", "DEMO", 24, "local");

        await runner.RunOnceAsync(schedule, CancellationToken.None);
        var first = host.OnlyMarkdownFile();
        var callsAfterFirst = llm.CallCount;

        await runner.RunOnceAsync(schedule, CancellationToken.None);

        llm.CallCount.Should().Be(callsAfterFirst).And.Be(1);
        host.OnlyMarkdownFile().Should().Be(first);
    }

    // Reviewer finding 2: markup between digit groups hides the card number from a scan of the storage text. The plain
    // text reads 4111 1111 1111 1111, so the item must still be blocked.
    [Fact]
    public async Task Card_number_split_by_markup_is_blocked()
    {
        var llm = new CapturingLlm(Summary);
        using var host = new Host(new FakeMcp(Page("1", "<p>4111 <strong>1111</strong> 1111 1111</p>")), llm);

        var body = await host.PostSummaryBody(PageUrl);

        llm.CallCount.Should().Be(0);
        host.MarkdownFiles().Should().BeEmpty();
        body.Should().NotContain("1111");
    }

    // Reviewer ruling challenged: a schedule that names the brain destination must not silently write local output.
    [Fact]
    public async Task Scheduled_run_with_brain_destination_is_refused_and_runs_nothing()
    {
        var llm = new CapturingLlm(Summary);
        using var host = new Host(new FakeMcp(Page("1", "<p>Users sign in.</p>")), llm);
        var runner = host.Services.GetRequiredService<ScheduledRunner>();

        await runner.RunOnceAsync(new ScheduleSettings("pm-brain", "DEMO", 24, "brain"), CancellationToken.None);

        llm.CallCount.Should().Be(0);
        host.MarkdownFiles().Should().BeEmpty();
    }

    private static FakePage Page(string id, string body) => new(id, "DEMO", "Login", PageUrl, body);

    private sealed record FakePage(string Id, string Space, string Title, string Url, string Body)
    {
    }

    // Serves pages in the DEMO space. Markdown bodies are served only where the test sets them.
    private sealed class FakeMcp(params FakePage[] pages) : IMcpClient
    {
        private readonly Dictionary<string, FakePage> _pages = pages.ToDictionary(p => p.Id, StringComparer.Ordinal);
        public Dictionary<string, string> Markdown { get; } = new(StringComparer.Ordinal);

        public Task<bool> PageIsInSpaceAsync(string pageId, string space, CancellationToken ct) =>
            Task.FromResult(_pages.TryGetValue(pageId, out var p) && p.Space == space);

        public Task<IReadOnlyList<McpPageSummary>> ListPagesAsync(string space, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<McpPageSummary>>(_pages.Values
                .Where(p => p.Space == space)
                .Select(p => new McpPageSummary(p.Id, p.Title, p.Url, DateTimeOffset.UnixEpoch))
                .ToList());

        public Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct)
        {
            var p = _pages[pageId];
            var body = asMarkdown && Markdown.TryGetValue(pageId, out var md) ? md : p.Body;
            return Task.FromResult(new McpPage(p.Id, p.Space, p.Title, p.Url, body, DateTimeOffset.UnixEpoch));
        }
    }

    private sealed class CapturingLlm(string reply = "", bool fail = false) : ILlmClient
    {
        public List<string> Prompts { get; } = [];
        public int CallCount => Prompts.Count;

        public Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)
        {
            Prompts.Add(prompt);
            if (fail)
                throw new HttpRequestException("connection refused");
            return Task.FromResult(reply);
        }
    }

    // One isolated host: its own output folder, database, fake MCP, and fake LLM.
    private sealed class Host : IDisposable
    {
        private readonly WebApplicationFactory<Program> _factory;
        private readonly string _root = Path.Combine(Path.GetTempPath(), "rs-live-" + Guid.NewGuid().ToString("N"));

        public Host(FakeMcp mcp, CapturingLlm llm)
        {
            Output = Path.Combine(_root, "brain");
            Directory.CreateDirectory(_root); // the database file lives here and SQLite does not create folders
            _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            {
                b.UseSetting("App:ConfluenceHost", "example.invalid");
                b.UseSetting("App:ConfluenceSpaces:0", "DEMO");
                b.UseSetting("App:OutputRoot", Output);
                b.UseSetting("App:DatabasePath", Path.Combine(_root, "jobs.db"));
                b.UseSetting("App:SchedulesEnabled", "false");
                b.ConfigureServices(s =>
                {
                    s.AddSingleton<IMcpClient>(mcp);
                    s.AddSingleton<ILlmClient>(llm);
                });
            });
        }

        public string Output { get; }
        public IServiceProvider Services => _factory.Services;

        public async Task PostSummary(string url) => await PostSummaryBody(url);

        public async Task<string> PostSummaryBody(string url)
        {
            using var client = _factory.CreateClient();
            var response = await client.PostAsJsonAsync("/api/v1/summaries", new { pageUrl = url }, TestContext.Current.CancellationToken);
            return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        }

        public string[] MarkdownFiles() =>
            Directory.Exists(Output) ? Directory.GetFiles(Output, "*.md", SearchOption.AllDirectories) : [];

        public string OnlyMarkdownFile()
        {
            var files = MarkdownFiles();
            files.Should().ContainSingle();
            return File.ReadAllText(files[0]);
        }

        public void Dispose()
        {
            _factory.Dispose();
            try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* best effort */ }
        }
    }
}
