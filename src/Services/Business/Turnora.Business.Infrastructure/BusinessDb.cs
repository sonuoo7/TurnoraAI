using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Turnora.Business.Infrastructure;

public sealed class BusinessRow
{
    public Guid BusinessId { get; set; }
    public required string DisplayName { get; set; }
}

public sealed class OfferingRow
{
    public Guid BusinessId { get; set; }
    public Guid OfferingId { get; set; }
    public required string Name { get; set; }
    public int DurationMinutes { get; set; }
    public required string ChecklistJson { get; set; }
}

public sealed class Receipt
{
    public Guid BusinessId { get; set; }
    public Guid ActorId { get; set; }
    public Guid Key { get; set; }
    public required string Operation { get; set; }
    public required string Fingerprint { get; set; }
    public required string Body { get; set; }
    public int Status { get; set; }
    public long CreatedAt { get; set; }
}

public sealed class BusinessDb(DbContextOptions<BusinessDb> options) : DbContext(options)
{
    public DbSet<BusinessRow> Businesses => Set<BusinessRow>();
    public DbSet<OfferingRow> Offerings => Set<OfferingRow>();
    public DbSet<Receipt> CommandReceipts => Set<Receipt>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        var businesses = model.Entity<BusinessRow>();
        businesses.HasKey(x => x.BusinessId);
        businesses.ToTable("Businesses", t => t.HasCheckConstraint("CK_DisplayName", "length(DisplayName) BETWEEN 1 AND 120"));
        var offerings = model.Entity<OfferingRow>();
        offerings.HasKey(x => new { x.BusinessId, x.OfferingId });
        offerings.HasOne<BusinessRow>().WithMany().HasForeignKey(x => x.BusinessId);
        offerings.ToTable("Offerings", t =>
        {
            t.HasCheckConstraint("CK_Name", "length(Name) BETWEEN 1 AND 80");
            t.HasCheckConstraint("CK_Minutes", "DurationMinutes BETWEEN 1 AND 240");
            t.HasCheckConstraint("CK_Checklist", "json_type(ChecklistJson) = 'array' AND json_array_length(ChecklistJson) <= 12");
        });
        var receipts = model.Entity<Receipt>();
        receipts.HasKey(x => new { x.BusinessId, x.ActorId, x.Operation, x.Key });
        receipts.HasOne<BusinessRow>().WithMany().HasForeignKey(x => x.BusinessId);
    }
}

public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<BusinessDb>
{
    public BusinessDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<BusinessDb>().UseSqlite("Data Source=business.design.db").Options);
}
