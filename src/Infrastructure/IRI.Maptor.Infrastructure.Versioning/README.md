# IRI.Maptor.Infrastructure.Versioning

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Infrastructure.Versioning?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Infrastructure.Versioning/)
[![Target](https://img.shields.io/badge/net8.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)

EF Core persistence for `IRI.Maptor.Core.Versioning` (feature-level spatial versioning
with competitive review). A consuming `DbContext` opts in with one call:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    modelBuilder.AddMaptorVersioning(); // schema "versioning" by default
}
```

The SQL Server provider plugin from `IRI.Maptor.Infrastructure.EfCore.SqlServer` (`UseMaptor()`) must
be active on the context — proposal/history geometry columns are typed `geography`
(matching typical live SHAPE columns byte-for-byte, and letting the overlap scan run
STIntersects directly against live data) and materialize into `Geometry<Point>` through it.

Contents:

- `Configurations/` — one `IEntityTypeConfiguration` per entity. Workflow constraints
  are enforced by the database itself via filtered unique indexes: at most one Open and
  one Resolved competition per feature, and one active proposal per editor + feature.
- `CanonicalAttributeSerializer` — attribute dictionaries ⇄ canonical JSON (ordinally
  sorted keys, invariant culture, ISO-8601 dates) so stored state is diffable and stable.
- `EfSchemaSignatureCalculator` — computes a layer's schema signature from EF model
  metadata (call at API startup and stamp into `VersionedLayer`).

Notes:

- The **spatial index** on `Proposal.ProposedGeometry` / `FeatureHistory.Geometry`
  cannot be declared through EF — add `CREATE SPATIAL INDEX` statements to the migration
  by hand (geography grid; no bounding box required).
- Services (submission, review, commit, inbox, history) are in `Services/`.

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Infrastructure.Versioning/) ·
[Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) ·
[Back to IRI.Maptor.Infrastructure](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Infrastructure/README.md)
