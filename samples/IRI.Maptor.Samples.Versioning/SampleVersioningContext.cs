using IRI.Maptor.Infrastructure.EfCore.SqlServer.Extensions;
using IRI.Maptor.Infrastructure.Versioning;
using IRI.Maptor.Samples.Versioning.Model;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Samples.Versioning;

/// <summary>
/// The sample database: two feature tables in the <c>net</c> schema plus the versioning tables
/// (<c>versioning</c> schema) that <see cref="ModelBuilderExtensions.AddMaptorVersioning"/> adds.
/// </summary>
public class SampleVersioningContext : DbContext
{
    public const string FeatureSchema = "net";

    private readonly string _connectionString;

    public SampleVersioningContext(string connectionString)
    {
        _connectionString = connectionString;
    }

    public DbSet<WaterPipe> WaterPipes => Set<WaterPipe>();

    public DbSet<PumpStation> PumpStations => Set<PumpStation>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder.UseSqlServer(_connectionString, sql => sql.UseMaptor());

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigureFeature<WaterPipe>(modelBuilder, "WaterPipe");
        ConfigureFeature<PumpStation>(modelBuilder, "PumpStation");

        modelBuilder.Entity<WaterPipe>().Property(e => e.Name).HasMaxLength(100);
        modelBuilder.Entity<WaterPipe>().Property(e => e.Material).HasMaxLength(50);
        modelBuilder.Entity<PumpStation>().Property(e => e.Name).HasMaxLength(100);
        modelBuilder.Entity<PumpStation>().Property(e => e.Status).HasMaxLength(50);

        modelBuilder.AddMaptorVersioning();
    }

    private static void ConfigureFeature<TEntity>(ModelBuilder modelBuilder, string table)
        where TEntity : SampleFeature
    {
        var entity = modelBuilder.Entity<TEntity>();

        entity.ToTable(table, FeatureSchema);
        entity.HasKey(e => e.Id);
        entity.Property(e => e.SHAPE).HasColumnType("geography");
        entity.Property(e => e.RowVersion).IsRowVersion();
        entity.Property(e => e.CreatedByFullName).HasMaxLength(200);
        entity.Property(e => e.LastUpdatedByFullName).HasMaxLength(200);
    }
}
