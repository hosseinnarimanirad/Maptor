# IRI.Maptor.Core.Versioning

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Core.Versioning?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Core.Versioning/)
[![Target](https://img.shields.io/badge/netstandard2.1-512BD4)](https://learn.microsoft.com/dotnet/standard/net-standard)

Core model for **feature-level spatial versioning with competitive review**: edits to
individual features are captured as *proposals* grouped in single-editor *sessions*;
proposals targeting the same feature form a *competition* that a reviewer resolves by
selecting one winner; an approver commits the winner to the live state, with full
decision history preserved.

The flow in a short video, from two editors' proposals to the approved feature:

https://github.com/user-attachments/assets/3cc74122-737e-4763-80a4-e49b201043fd

## Installation

```bash
dotnet add package IRI.Maptor.Core.Versioning
```

## Features

This project is EF/UI-free (netstandard2.1) and holds:

- **Entities** — `VersionedLayer`, `VersionSession`, `Proposal`, `Competition`,
  `DecisionRecord`, `CommitBatch`, `FeatureHistory`, `VersionNotification`,
  `OverlapSuggestion`.
- **Enums** — proposal/competition/session states, decision actions, notification types.
- **Guards** (`VersioningGuards`) — pure transition-rule functions shared by client UI
  (enable/disable actions) and server services (the authority).
- **SchemaSignatureCalculator** — hash of a layer's field schema, used to detect drift
  between a proposal's serialized attributes and the current table schema.
- **DTOs** — submission/result contracts shared between client and server.

Persistence lives in `IRI.Maptor.Infrastructure.Versioning`. The design documents
(workflow, data model, architecture, UI) are not part of this repository; the `D1`–`D44` and `doc nn §n`
marks in code comments are their decision and section numbers.

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Core.Versioning/) · [Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) · [Back to IRI.Maptor.Core](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/README.md)
