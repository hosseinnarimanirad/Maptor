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
- Services are in `Services/`: submission, review, commit, inbox, history, the editor's own
  sessions and edits (`VersioningQueryService`), and the counted report (`VersioningReportService`:
  an approver sees everyone, a reviewer the editors whose proposals they have decided, an editor
  themselves; the host says which by `VersioningReportAccess`).
- **A new version can add columns to the versioning tables**: after updating the package, add a
  migration in your own project. The latest such change: `Proposal.GeometryChanged` and
  `Proposal.ChangedAttributeCount` (both nullable), filled at submit for an update by comparing it
  with the live feature. Proposals stored before the migration keep them empty and are counted in
  none of the report's "what changed" columns.

## Switching versioning on or off for a layer

A layer is under versioning when its `VersionedLayer` row has `IsVersioningEnabled = true`.
Every direct save asks `VersionedLayerGate` whether its layer is under versioning; if it is,
the save is refused and the edit has to be submitted as a proposal.

The gate reads the list of enabled layers from the database and keeps it for **60 seconds**
in each process, because it is asked on every save. So a change of the flag does not apply
at once:

| You do | During the next 60 seconds | After that |
|---|---|---|
| Switch a layer **on** | Direct saves are still accepted and go to the live table without review | Direct saves are refused |
| Switch a layer **off** | Direct saves are still refused; proposals are still required | Direct saves are accepted |

What to do:

- If you change the flag in the database by hand, **restart the API** (or wait a minute, with
  no editor saving to that layer meanwhile). Switching on while editors are working is the
  case that matters: a save in that minute skips review.
- If your own code changes the flag, call `VersionedLayerGate.InvalidateCache()` right after
  the change. It clears the list of the process it runs in; other API processes still wait
  up to 60 seconds.

When the list cannot be read (a timeout, a dropped connection), the gate does not open: it
keeps judging by the last list it read, or refuses the save when it has never read one. Only
a database without the versioning tables counts as "no layer is under versioning".

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Infrastructure.Versioning/) ·
[Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) ·
[Back to IRI.Maptor.Infrastructure](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Infrastructure/README.md)
