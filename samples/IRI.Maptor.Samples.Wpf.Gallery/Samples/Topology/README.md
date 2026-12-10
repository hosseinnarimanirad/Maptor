# Topology

Rules say what right data looks like: a valve stands on a main, a service pipe starts on a main and ends at a meter,
parcels neither overlap nor leave a strip between them. A check reads the layers against the rules and lists every
place where the data breaks one. This page shows it on a made-up water network that looks right and is not: nine
mistakes are planted in it. No base map and no data file.

![Topology](screenshot.png)

The same in a 75-second video:

https://github.com/user-attachments/assets/3d0b4597-1fdb-4e0c-9c64-9c73172dc020

## What it shows

- **Rules** lists the rule set: five rules over five layers. Every rule starts switched off; switch on the ones to
  check. A rule opens to its distances and to what each kind of issue counts as (error, warning, notice, hidden).
  The lamp beside a rule explains it with a figure for each kind.
- **Check** runs the rules that are on, over the whole data, one layer or the map extent, with progress and Cancel.
- **Issues** lists what the check found, grouped by rule, with the features involved. Choosing an issue goes to it
  on the map. The issues are drawn on the map in the colour of their severity; **Show on map** hides them.
- Most issues come with a **fix**: the valve moves onto the main, the short pipe is extended, the long one cut, the
  second meter removed, the overlap cut from one parcel, the gap given to one. **Preview** draws the result before
  **Apply** changes the layer. Where there is a choice (which parcel gives way), the fix box lists the choices. A
  fix is refused when it would break another rule.
- **Check again** after fixing: the Issues panel then says what is gone, what is new and what is still there.
- **Start over** puts the mistakes back.

The planted mistakes: two valves beside their main, two service pipes that stop short of the main and one that
runs past it, one meter entered twice, one parcel that leans into its neighbour, and two that lean away from theirs.
They are a few metres large so that they can be seen, and the rule set's distances are larger than usual for the
same reason (0.5 m is a common choice).

## The essential code

A rule set is data. Layers are named as the application names them; ranks say what moves when two layers disagree.

```csharp
var ruleSet = new TopologyRuleSet("gallery", 1,
    [
        new TopologyLayer("Mains", GeometryType.LineString, rank: 2),
        new TopologyLayer("Service pipes", GeometryType.LineString, rank: 1),
        new TopologyLayer("Valves", GeometryType.Point),
        new TopologyLayer("Parcels", GeometryType.Polygon),
    ],
    [
        new TopologyRule("gallery.valves.onMain", PointOnLineRuleType.TypeId, "Valves", "Mains"),
        new TopologyRule("gallery.parcels.noOverlap", PolygonsNoOverlapRuleType.TypeId, "Parcels"),
    ]);
```

One workspace is shared by the three panels and the map overlay. The last argument says which map layers hold a
layer of the rule set.

```csharp
var workspace = new TopologyWorkspace(presenter, ruleSet, StandardRuleTypes.CreateCatalog(),
    name => layers.Where(layer => layer.LayerName == name).ToList());

var overlay = new TopologyOverlay(presenter) { IsShown = true };
var fixes = new TopologyFixSession(workspace);      // fixes become edits of the map layers

rulesView.DataContext = new TopologyRulesPanelViewModel(workspace);
checkView.DataContext = new TopologyCheckPanelViewModel(workspace, onChecked: OpenIssuesPanel);
issuesView.DataContext = new TopologyIssuesPanelViewModel(workspace, overlay, fixes);
```

The panels are Maptor's own views in `MapSidePanel`s, in a grid column beside the map:

```xml
<maptor:MapSidePanel Grid.Column="1" IconKind="FormatListChecks" ScrollsContent="False"
                     Title="{Binding [topology_panel_issuesTitle], Source={StaticResource Localization}}">
    <maptor:TopologyIssuesPanelView />
</maptor:MapSidePanel>
```

The check itself needs no map: `ValidationRunner` in `IRI.Maptor.Core.Topology` runs a rule set over any
`ITopologyFeatureSource`, on a server as well.

## How to run

```bash
dotnet run --project samples/IRI.Maptor.Samples.Wpf.Gallery -- --sample Topology
```

or pick **Topology** in the list. Source: [`TopologySample.xaml`](TopologySample.xaml),
[`TopologySample.xaml.cs`](TopologySample.xaml.cs), [`TopologyScene.cs`](TopologyScene.cs).

---
[Back to the gallery](../../README.md) · [Samples index](../../../README.md)
