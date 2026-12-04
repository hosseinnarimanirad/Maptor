using System.Collections.Generic;

namespace IRI.Maptor.Presentation.Wpf.Services.Project;

public class MapProjectLoadResult
{
    public bool Succeeded { get; set; }

    /// <summary>
    /// Display names of the project entries that could not be restored
    /// (missing source files, failed imports, ...).
    /// </summary>
    public List<string> SkippedLayers { get; } = [];

    /// <summary>
    /// What is on the map but not as it was saved: the name of a layer whose saved style could not be
    /// applied, the name of a drawing that could not be read, or the error of a later step (layer order,
    /// base map, snapping, extent) that failed while the others went on.
    /// </summary>
    public List<string> NotRestored { get; } = [];
}
