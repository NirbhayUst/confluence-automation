using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using RequirementStories.Application.Jobs;
using RequirementStories.Domain;

namespace RequirementStories.Infrastructure;

// NFR-04: the jobs table. Status is a column for queries; the full job is kept as JSON so the schema stays small.
public sealed class JobRow
{
    public string Id { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public string Payload { get; set; } = string.Empty;
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<JobRow> Jobs => Set<JobRow>();

    // FR-TRC-02: the last published hash per source.
    public DbSet<PublishedFileRow> PublishedFiles => Set<PublishedFileRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<JobRow>(b =>
        {
            b.HasKey(j => j.Id);
            b.Property(j => j.Id).HasMaxLength(128);
            b.Property(j => j.Status).HasMaxLength(32);
            b.HasIndex(j => j.Status);
        });

        modelBuilder.Entity<PublishedFileRow>(b =>
        {
            b.HasKey(p => p.SourceId);
            b.Property(p => p.SourceId).HasMaxLength(128);
            b.Property(p => p.ContentHash).HasMaxLength(128);
        });
    }
}

// FR-JOB-01..02: job state persisted in SQLite (EF Core), readable again after a restart.
public sealed class EfJobStore(AppDbContext db) : IJobStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task SaveAsync(Job job, CancellationToken ct)
    {
        var row = await db.Jobs.FindAsync([job.Id], ct);
        if (row is null)
        {
            row = new JobRow { Id = job.Id };
            db.Jobs.Add(row);
        }
        row.Status = job.Status.ToString();
        row.CreatedAt = job.CreatedAt;
        row.Payload = JsonSerializer.Serialize(job, Json);
        await db.SaveChangesAsync(ct);
    }

    public async Task<Job?> GetAsync(string id, CancellationToken ct)
    {
        var row = await db.Jobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id, ct);
        return row is null ? null : JsonSerializer.Deserialize<Job>(row.Payload, Json);
    }

    public async Task<IReadOnlyList<Job>> ListAsync(CancellationToken ct)
    {
        // SQLite cannot order by DateTimeOffset in SQL, so the sort happens here.
        var rows = await db.Jobs.AsNoTracking().ToListAsync(ct);
        return rows
            .OrderBy(r => r.CreatedAt)
            .Select(r => JsonSerializer.Deserialize<Job>(r.Payload, Json)!)
            .ToList();
    }
}
