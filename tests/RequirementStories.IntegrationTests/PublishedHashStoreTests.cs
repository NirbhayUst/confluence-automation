using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using RequirementStories.Application.Jobs;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-TRC-02, FR-AUT-03: the last-written hash per source, and the New, Changed and Unchanged classification.
public class PublishedHashStoreTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), "rs-hashes-" + Guid.NewGuid().ToString("N") + ".db");

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_dbPath}").Options);

    [Fact]
    public async Task Round_trips_hash_per_source()
    {
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync();
        var store = new EfPublishedHashStore(db);

        await store.SetAsync("page-1", "h1", "userstories/pm/a--00000000.md", CancellationToken.None);
        await store.SetAsync("page-2", "other", "userstories/pm/b--00000001.md", CancellationToken.None);
        await store.SetAsync("page-1", "h2", "userstories/pm/a--00000000.md", CancellationToken.None);

        (await store.GetHashAsync("page-1", CancellationToken.None)).Should().Be("h2");
        (await store.GetHashAsync("page-2", CancellationToken.None)).Should().Be("other");
        (await store.GetHashAsync("never-published", CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public void Classify_returns_New_when_never_published()
    {
        ChangeDetector.Classify(null, "h").Should().Be(ChangeStatus.New);
    }

    [Fact]
    public void Classify_returns_Changed_when_hash_differs()
    {
        ChangeDetector.Classify("h1", "h2").Should().Be(ChangeStatus.Changed);
    }

    [Fact]
    public void Classify_returns_Unchanged_when_hash_matches()
    {
        ChangeDetector.Classify("h1", "h1").Should().Be(ChangeStatus.Unchanged);
    }

    public void Dispose()
    {
        try { File.Delete(_dbPath); } catch (IOException) { /* best effort */ }
    }
}
