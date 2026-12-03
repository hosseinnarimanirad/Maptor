namespace IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

/// <summary>
/// Where a label with a fixed position sits against its point, as the editor's 3 x 3 grid shows
/// it: the cell is the side of the point the label is on. <see cref="Custom"/> is an SLD anchor
/// that is on none of the nine cells; the editor keeps it until a cell is picked.
/// </summary>
public enum LabelAnchorCell
{
    AboveLeft,
    Above,
    AboveRight,
    Left,
    Centre,
    Right,
    BelowLeft,
    Below,
    BelowRight,
    Custom,
}
