using Microsoft.EntityFrameworkCore;

namespace RequirementStories.Infrastructure;

// Creates the database for a new install. EnsureCreated does nothing when the file already exists; a schema change
// needs the old requirement-stories.db deleted once.
public static class DatabaseSchema
{
    public static void Ensure(AppDbContext db) => db.Database.EnsureCreated();
}
