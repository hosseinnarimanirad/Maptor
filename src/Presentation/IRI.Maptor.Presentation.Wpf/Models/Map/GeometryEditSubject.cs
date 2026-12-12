namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// What an edit changes, for the header of its geometry details: the layer's name and the feature's ID. Given to
/// <see cref="ViewModels.MapViewModelBase.EditAsync(Core.Common.Primitives.Geometry{Core.Common.Primitives.Point}, EditableFeatureLayerOptions?, GeometryEditSubject?)"/>
/// by whoever starts the edit; a sketch, or an edit of a geometry with no layer, has none.
/// </summary>
/// <param name="LayerName">The layer the geometry is in; null or empty when it has no name.</param>
/// <param name="FeatureId">The feature's ID in that layer; null for a drawing, which is a layer of its own.</param>
public sealed record GeometryEditSubject(string? LayerName, string? FeatureId)
{
    public bool HasLayerName => !string.IsNullOrWhiteSpace(LayerName);

    public bool HasFeatureId => !string.IsNullOrWhiteSpace(FeatureId);

    /// <summary>
    /// True when the edit may cut a line in two ("Split here"): whoever starts the edit then gets a geometry with
    /// more lines than it gave (a single line comes back as a multi-line) and decides what the pieces become.
    /// False by default, so an edit whose caller expects one line back never offers it.
    /// </summary>
    public bool CanSplit { get; init; }
}
