using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// Reviewer finding 6: EnsureCreated does nothing for a database that already exists, so a Phase 1 database
// has no PublishedFiles table. The schema step must add the missing table.
public class DatabaseSchemaTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), "rs-schema-" + Guid.NewGuid().ToString("N") + ".db");

    public void Dispose()
    {
        try { File.Delete(_dbPath); } catch (IOException) { /* best effort */ }
    }

    [Fact]
    public async Task Existing_database_without_publishedfiles_gets_the_table()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_dbPath}").Options;

        // A Phase 1 database: only the jobs table exists.
        await using (var old = new AppDbContext(options))
        {
            await old.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
            await old.Database.ExecuteSqlRawAsync(
                "CREATE TABLE Jobs (Id TEXT NOT NULL PRIMARY KEY, Status TEXT NOT NULL, CreatedAt TEXT NOT NULL, Payload TEXT NOT NULL)",
                TestContext.Current.CancellationToken);
        }

        await using var db = new AppDbContext(options);
        DatabaseSchema.Ensure(db);
        var store = new EfPublishedHashStore(db);

        await store.SetAsync("page-1", "h1", "userstories/pm/a--00000000.md", TestContext.Current.CancellationToken);

        (await store.GetHashAsync("page-1", TestContext.Current.CancellationToken)).Should().Be("h1");
    }
}
