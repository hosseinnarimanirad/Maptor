# Versioning sample

A small, complete setting for Maptor's spatial versioning (edit → review → approve → live): a database
with two layers of made-up data, and a web API with the versioning endpoints. It exists for two reasons:

- to try the versioning flow without building an application around it;
- to give the tests in `tests/IRI.Maptor.Tests/Versioning/Scenarios` something real to run against:
  they open the versioning windows of `IRI.Maptor.Presentation.Wpf`, press their buttons, and every
  press goes through HTTP to this API and into SQL Server.

The flow it serves, in a short video:

https://github.com/user-attachments/assets/3cc74122-737e-4763-80a4-e49b201043fd

## What is in it

| File | What it is |
|---|---|
| `Model/SampleFeature.cs` | Two feature tables: `WaterPipe` (lines) and `PumpStation` (points), with the columns versioning relies on (`Id`, `SHAPE`, `RowVersion`, the audit columns) |
| `SampleVersioningContext.cs` | The EF Core context: the two tables plus the versioning tables (`AddMaptorVersioning()`) |
| `SampleDatabase.cs` | Creates a database, fills it with 12 pipes and 4 stations (invented, near Lyon), registers both layers and switches versioning on for the pipes only |
| `SampleUsers.cs` | Six made-up people: three editors, two reviewers, one approver |
| `SampleApi.cs` | The web API: list and direct-save endpoints for the two layers, and the `/Versioning/...` endpoints, one service call each |
| `Program.cs` | Runs the API on `http://127.0.0.1:5199` until Enter is pressed, then drops the database |

There is no sign-in: a request says who it comes from with the `X-Sample-User` header (the user's id).
Do not copy that part into an application.

## Run

```
dotnet run --project samples/IRI.Maptor.Samples.Versioning
```

It needs a SQL Server it may create a database on. By default that is LocalDB
(`(localdb)\MSSQLLocalDB`, installed with Visual Studio); set `MAPTOR_SQLSERVER_TEST_CONNECTION` to a
connection string without a database name to use another server.

## The scenarios

```
dotnet test tests/IRI.Maptor.Tests/IRI.Maptor.Tests.csproj --filter "FullyQualifiedName~Versioning.Scenarios"
```

Each scenario creates its own database (`maptor_versioning_<random>`) and drops it at the end, so a run
takes about ten seconds per scenario. Without a reachable SQL Server the scenarios are skipped.
A scenario whose name starts with `KnownIssue_` describes behaviour that is wrong today: it passes
while the issue exists, and has to be rewritten when the issue is fixed.
