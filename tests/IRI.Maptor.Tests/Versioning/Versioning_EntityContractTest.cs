using System.Linq;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.Versioning;
using IRI.Maptor.Samples.Versioning;
using IRI.Maptor.Samples.Versioning.Model;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning;

/// <summary>What a feature table must have to be under versioning. Reads the EF model only: no database is opened.</summary>
public class Versioning_EntityContractTest
{
    private sealed class Note
    {
        public string Code { get; set; } = string.Empty;

        public string? Text { get; set; }
    }

    private sealed class NotesContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            => optionsBuilder.UseSqlServer("Server=(none)");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Note>().HasKey(n => n.Code);
    }

    [Fact]
    public void AFeatureTable_WithKeyRowVersionAndOneGeometry_CanBeVersioned()
    {
        using var context = new SampleVersioningContext("Server=(none)");

        var pipes = context.Model.FindEntityType(typeof(WaterPipe))!;

        Assert.Empty(VersionedEntityContract.FindProblems(pipes));

        VersionedEntityContract.Require(pipes);
    }

    [Fact]
    public void ATable_WithoutThem_IsRefused_WithEveryReason()
    {
        using var context = new NotesContext();

        var notes = context.Model.FindEntityType(typeof(Note))!;

        var problems = VersionedEntityContract.FindProblems(notes);

        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, p => p.Contains("key"));
        Assert.Contains(problems, p => p.Contains(VersioningSystemAttributes.RowVersion));
        Assert.Contains(problems, p => p.Contains("geometry"));

        var refused = Assert.Throws<VersioningException>(() => VersionedEntityContract.Require(notes));

        Assert.Equal("LayerNotVersionable", refused.Code);
        Assert.Equal(nameof(Note), Assert.Single(refused.MessageResourceParameters!));
    }
}
