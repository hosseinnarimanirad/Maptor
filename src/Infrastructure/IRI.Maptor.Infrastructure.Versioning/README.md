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
directly against live data) and materialize into `Geometry<Point>` through it. **SQL Server is
the only database supported**: the overlap scan and the live-feature reads are T-SQL.

## What a feature table needs

A table can be put under versioning when its entity has:

| | Rule |
|---|---|
| Key | one whole-number column (`short`, `int` or `long`) |
| `RowVersion` | `byte[]`, a concurrency token (`IsRowVersion()` / `[Timestamp]`) |
| Geometry | exactly one `Geometry<Point>` property (any name) |
| Audit columns (optional) | `CreatedById`, `CreatedByFullName`, `CreatedAt`, `LastUpdatedById`, `LastUpdatedByFullName`, `LastUpdatedAt`: filled at commit when present |

The names are constants of `VersioningSystemAttributes` (Core). `VersionedEntityContract` checks a
table: `Require` throws `LayerNotVersionable` (call it when a layer is switched on; submit calls it
too), `FindProblemsAsync` lists every registered layer that does not fit (for a start-up log).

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
- **Values are checked at submit** (`ProposalValueCheck`): a value that cannot become its column's
  type, a text longer than the column, or an empty value for a required column is refused with
  `InvalidAttributeValue` and the field's name. What only the database knows (a unique index, a
  check constraint, a foreign key) is found at commit and answered with `LiveWriteRefused`, naming
  the layer and the features; nothing of that batch is written.
- **Withdraw** (`WithdrawService`): an editor takes back one proposal, or every waiting proposal of
  a session (all or nothing), while the reviewer has not decided. A competition left with no
  proposal is dissolved.
- **Overlap hints** (`OverlapScan`): a proposal is "the same object" as a live feature of its layer
  or another editor's waiting proposal when, within 1 m, at least half of the smaller of the two
  lies on the other (length for lines, area for polygons; points within 1 m). Crossing or touching
  is not an overlap. Hints are deleted when either proposal is committed, rejected or withdrawn.
- **A commit writes only what the editor changed.** For an update, the names of the changed
  attributes are stored at submit (`Proposal.ChangedAttributeNamesJson`); the commit writes those
  (and the geometry when it changed), so a stale proposal accepted with the override no longer puts
  the editor's old copy of the other fields over what went live meanwhile. A proposal stored before
  that column existed is written whole, as before.
- **Table changed since submit**: review and approval queue rows carry `IsSchemaChanged` when the
  layer's schema signature is no longer the one stored on the proposal
  (`VersioningGuards.IsSchemaChanged`). It is a flag for the person deciding, not a stop.
- **Bulk review** (`ReviewService.BulkAcceptAsync` / `BulkRejectAsync`): single proposals only, each
  saved alone; a rejection takes one reason for all. A queue row of a single proposal names its
  session (`SingleSessionId`, `SingleSessionTitle`) so a client can narrow the list to one session.
- Services are in `Services/`: submission, review, commit, withdraw, inbox, history, the editor's own
  sessions and edits (`VersioningQueryService`), and the counted report (`VersioningReportService`:
  an approver sees everyone, a reviewer the editors whose proposals they have decided, an editor
  themselves; the host says which by `VersioningReportAccess`).
- **A new version can add columns to the versioning tables**: after updating the package, add a
  migration in your own project. The latest such changes: `Proposal.GeometryChanged`,
  `Proposal.ChangedAttributeCount` and `Proposal.ChangedAttributeNamesJson` (all nullable), filled at
  submit for an update by comparing it with the live feature. Proposals stored before the migration keep them empty and are counted in
  none of the report's "what changed" columns.

## Switching versioning on or off for a layer

A layer is under versioning when its `VersionedLayer` row has `IsVersioningEnabled = true`.
Every direct save asks `VersionedLayerGate` whether its layer is under versioning; if it is,
the save is refused and the edit has to be submitted as a proposal.

The supported way to change it is `VersionedLayerSwitch.SetAsync(context, layerKey, isEnabled)`, called from
an endpoint that only an administrator may use. It refuses to switch a layer **on** when its table cannot be
versioned, and **off** while proposals on it wait for review or approval, and it applies at once in the
process it runs in. The rest of this section matters when the flag is changed any other way, or when several
API processes share the database.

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
- If your own code changes the flag without `VersionedLayerSwitch`, call
  `VersionedLayerGate.InvalidateCache()` right after the change. It clears the list of the process it runs in; other API processes still wait
  up to 60 seconds.

When the list cannot be read (a timeout, a dropped connection), the gate does not open: it
keeps judging by the last list it read, or refuses the save when it has never read one. Only
a database without the versioning tables counts as "no layer is under versioning".

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Infrastructure.Versioning/) ·
[Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) ·
[Back to IRI.Maptor.Infrastructure](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Infrastructure/README.md)
