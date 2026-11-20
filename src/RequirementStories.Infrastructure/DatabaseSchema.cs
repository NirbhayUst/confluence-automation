using Microsoft.EntityFrameworkCore;

namespace RequirementStories.Infrastructure;

// NFR-04, FR-TRC-02: makes the schema usable for a new database and for one created before a table existed.
// EnsureCreated does nothing when the database file already exists, so tables added later are created explicitly.
public static class DatabaseSchema
{
    public static void Ensure(AppDbContext db)
    {
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS PublishedFiles (
                SourceId TEXT NOT NULL PRIMARY KEY,
                ContentHash TEXT NOT NULL,
                Path TEXT NOT NULL,
                PublishedAt TEXT NOT NULL)
            """);
    }
}
