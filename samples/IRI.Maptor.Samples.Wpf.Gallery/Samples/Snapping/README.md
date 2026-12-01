# Snapping

While you draw, measure or edit, a point near something on the map jumps onto it, and a marker says what it found.
This page shows snapping on its own: a made-up neighbourhood where every kind of target has a clear spot, with no
base map and no data file.

![Snapping](screenshot.png)

The same in a 53-second video:

https://github.com/user-attachments/assets/2d058313-d4b3-40b0-bd76-e3ba9565faec

## What it shows

- The five kinds, in the order they win: **line end** (filled square), **vertex** (open square; a point feature
  counts as one), **intersection** (X; where two edges cross or meet with no vertex there), **midpoint** (triangle)
  and **edge** (circle). A small label beside the marker names the kind and the layer, for example
  "Vertex — Towers".
- The marker key floats on the map (over the water, where nothing is snapped to); its lamp is an `InfoTip` with the
  rest. The layer names on the map are WPF elements in a `SpecialPointLayer`, so nothing snaps to them.
- **Ctrl** places a point freely. The magnet on `SketchBarView` turns snapping off; the arrow beside it lists the
  kinds, the drawings and the layers, each with a check box.
- Layers are chosen, not all taken: Water and Park are there for the look and are unticked from code.
- Drawings are targets too: what you draw can be snapped to by the next drawing.
- Editing: **New plot** is sketched a few metres off the parcels. Choose **Edit** in its menu in Drawings and drag
  its corners onto the parcel corners and the street.
- The scene has the cases worth trying: a street crossing and a T junction without a vertex, a power line crossing a
  street (an intersection of two layers), towers that are point features on the vertices of a line, and long parcel
  sides for midpoints and edges.

## The essential code

```xml
<Grid>
    <maptor:MapViewer x:Name="map" MapAction="{Binding MapAction, Mode=OneWay}" />
    <!-- the snapping switch and its list live on the sketch bar -->
    <maptor:SketchBarView DataContext="{Binding}" />
</Grid>
```

```csharp
// snapping is on by default and takes every visible vector layer; nothing to set up
foreach (var layer in SnappingScene.CreateLayers())
    presenter.AddLayer(layer);

// leave layers out by name, as a user would untick them in the list
presenter.SketchBar.Snapping.RestoreUncheckedLayerNames(["Water", "Park"]);

// no base map
presenter.InitializeSettings(ProxySettings.Default, new BaseMapSettings { InitialBaseMap = BaseMapType.None },
                             new MapSettings { InitialExtent = SnappingScene.Extent }, GeneralSettings.Default);
```

## How to run

```bash
dotnet run --project samples/IRI.Maptor.Samples.Wpf.Gallery -- --sample Snapping
```

or pick **Snapping** in the list. Source: [`SnappingSample.xaml`](SnappingSample.xaml),
[`SnappingSample.xaml.cs`](SnappingSample.xaml.cs), [`SnappingScene.cs`](SnappingScene.cs).

---
[Back to the gallery](../../README.md) · [Samples index](../../../README.md)
