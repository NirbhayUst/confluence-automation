using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using RequirementStories.Application.Publishing;

namespace RequirementStories.Infrastructure;

// FR-GH-01: GitHub REST calls for one repository. Token comes from GITHUB_TOKEN (FR-CFG-02) and is only sent as a header.
// Commits use the Git data API: one blob per file, one tree, one commit, then the branch ref moves (FR-GH-05).
public sealed class GitHubRestClient(HttpClient http, string repo) : IGitHubClient
{
    private readonly string _repoPath = "/repos/" + repo;

    public async Task<string?> GetFileContentAsync(string path, string branch, CancellationToken ct)
    {
        using var response = await http.GetAsync($"{_repoPath}/contents/{Escape(path)}?ref={Uri.EscapeDataString(branch)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();

        var json = await ReadObject(response, ct);
        var base64 = json["content"]!.GetValue<string>().Replace("\n", string.Empty, StringComparison.Ordinal);
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
    }

    public async Task<string> GetBranchHeadShaAsync(string branch, CancellationToken ct) =>
        (await GetObject($"{_repoPath}/git/ref/heads/{Uri.EscapeDataString(branch)}", ct))["object"]!["sha"]!.GetValue<string>();

    public async Task CreateBranchAsync(string branch, string fromSha, CancellationToken ct) =>
        await Send(HttpMethod.Post, $"{_repoPath}/git/refs", new JsonObject
        {
            ["ref"] = "refs/heads/" + branch,
            ["sha"] = fromSha,
        }, ct);

    public async Task CommitFilesAsync(string branch, IReadOnlyList<RenderedFile> files, string message, CancellationToken ct)
    {
        var headSha = await GetBranchHeadShaAsync(branch, ct);
        var headCommit = await GetObject($"{_repoPath}/git/commits/{headSha}", ct);
        var baseTree = headCommit["tree"]!["sha"]!.GetValue<string>();

        var entries = new JsonArray();
        foreach (var file in files)
        {
            var blob = await Send(HttpMethod.Post, $"{_repoPath}/git/blobs", new JsonObject
            {
                ["content"] = file.Content,
                ["encoding"] = "utf-8",
            }, ct);
            entries.Add(new JsonObject
            {
                ["path"] = file.RelativePath,
                ["mode"] = "100644",
                ["type"] = "blob",
                ["sha"] = blob["sha"]!.GetValue<string>(),
            });
        }

        var tree = await Send(HttpMethod.Post, $"{_repoPath}/git/trees", new JsonObject
        {
            ["base_tree"] = baseTree,
            ["tree"] = entries,
        }, ct);

        var commit = await Send(HttpMethod.Post, $"{_repoPath}/git/commits", new JsonObject
        {
            ["message"] = message,
            ["tree"] = tree["sha"]!.GetValue<string>(),
            ["parents"] = new JsonArray(headSha),
        }, ct);

        await Send(HttpMethod.Patch, $"{_repoPath}/git/refs/heads/{Uri.EscapeDataString(branch)}", new JsonObject
        {
            ["sha"] = commit["sha"]!.GetValue<string>(),
            ["force"] = false,
        }, ct);
    }

    public async Task<string> CreatePullRequestAsync(string head, string baseBranch, string title, string body, CancellationToken ct)
    {
        var pr = await Send(HttpMethod.Post, $"{_repoPath}/pulls", new JsonObject
        {
            ["title"] = title,
            ["head"] = head,
            ["base"] = baseBranch,
            ["body"] = body,
        }, ct);
        return pr["html_url"]!.GetValue<string>();
    }

    public async Task DeleteBranchAsync(string branch, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{_repoPath}/git/refs/heads/{Uri.EscapeDataString(branch)}");
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode != HttpStatusCode.NotFound)
            response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<string>> OpenPullRequestsTouchingAsync(string path, CancellationToken ct)
    {
        using var listResponse = await http.GetAsync($"{_repoPath}/pulls?state=open&per_page=100", ct);
        listResponse.EnsureSuccessStatusCode();
        var pulls = await listResponse.Content.ReadFromJsonAsync<JsonArray>(ct) ?? [];

        var urls = new List<string>();
        foreach (var pull in pulls)
        {
            var number = pull!["number"]!.GetValue<int>();
            using var filesResponse = await http.GetAsync($"{_repoPath}/pulls/{number}/files?per_page=100", ct);
            filesResponse.EnsureSuccessStatusCode();
            var files = await filesResponse.Content.ReadFromJsonAsync<JsonArray>(ct) ?? [];
            if (files.Any(f => string.Equals(f!["filename"]?.GetValue<string>(), path, StringComparison.Ordinal)))
                urls.Add(pull["html_url"]!.GetValue<string>());
        }
        return urls;
    }

    private async Task<JsonObject> GetObject(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        return await ReadObject(response, ct);
    }

    private async Task<JsonObject> Send(HttpMethod method, string url, JsonObject body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await ReadObject(response, ct);
    }

    private static async Task<JsonObject> ReadObject(HttpResponseMessage response, CancellationToken ct) =>
        await response.Content.ReadFromJsonAsync<JsonObject>(ct) ?? new JsonObject();

    // Keeps the slashes that separate folders in a path.
    private static string Escape(string path) =>
        string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
}
