namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// Something the map's own user interface offers that an application may switch off for the current user, asked
/// through <see cref="MapCapabilities"/>. A name says what the thing does, never who may use it. Only what some
/// application wants to restrict belongs here; a button an application puts in its own views is switched there.
/// </summary>
public enum MapCapability
{
    /// <summary>The geometry details (coordinate grid, parts, tools) of the geometry being edited or drawn.</summary>
    GeometryDetails = 1,
}
