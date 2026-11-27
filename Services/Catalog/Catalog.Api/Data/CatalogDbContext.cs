using Microsoft.EntityFrameworkCore;

namespace TrailRent.Catalog.Api.Data;

/// <summary>Hiking equipment available for rent.</summary>
public sealed class Product
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public decimal DailyPrice { get; set; }
    public int Stock { get; set; }
}

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(e =>
        {
            e.ToTable("Products");
            e.Property(p => p.Name).HasMaxLength(200).IsRequired();
            e.Property(p => p.Category).HasMaxLength(100).IsRequired();
            e.Property(p => p.DailyPrice).HasPrecision(10, 2);
            e.HasIndex(p => p.Name).IsUnique();
        });
    }
}
