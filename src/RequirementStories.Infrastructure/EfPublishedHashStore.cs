using Microsoft.EntityFrameworkCore;
using RequirementStories.Application.Publishing;

namespace RequirementStories.Infrastructure;

// FR-TRC-02: one row per source, holding the hash of the last file written for it.
public sealed class PublishedFileRow
{
    public string SourceId { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public DateTimeOffset PublishedAt { get; set; }
}

// FR-TRC-02: stored in the same SQLite file as jobs. The schema is created by EnsureCreated (no migrations).
public sealed class EfPublishedHashStore(AppDbContext db) : IPublishedHashStore
{
    public async Task<string?> GetHashAsync(string sourceId, CancellationToken ct) =>
        (await db.PublishedFiles.FindAsync([sourceId], ct))?.ContentHash;

    public async Task SetAsync(string sourceId, string contentHash, string path, CancellationToken ct)
    {
        var row = await db.PublishedFiles.FindAsync([sourceId], ct);
        if (row is null)
        {
            db.PublishedFiles.Add(new PublishedFileRow
            {
                SourceId = sourceId,
                ContentHash = contentHash,
                Path = path,
                PublishedAt = DateTimeOffset.UtcNow,
            });
        }
        else
        {
            row.ContentHash = contentHash;
            row.Path = path;
            row.PublishedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }
}
