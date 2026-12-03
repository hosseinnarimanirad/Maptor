using System.ComponentModel;

using IRI.Maptor.Core.Spatial.Model;

namespace IRI.Maptor.Presentation.Wpf.Models;

public class Tile : TileInfo, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;

    public bool IsValid { get; set; }

    public bool IsProcessing { get; set; }

    /// <summary>The drawing of the layer (<see cref="TileManager.DrawGeneration"/>) the picture in progress is for.</summary>
    public int ProcessingGeneration { get; set; }

    public Tile(int row, int column, int zoomLevel) : base(row, column, zoomLevel)
    {
        this.IsValid = false;

        this.IsProcessing = false;
    }

    public static Tile Parse(TileInfo tileInfo)
    {
        return new Tile(tileInfo.RowNumber, tileInfo.ColumnNumber, tileInfo.ZoomLevel);
    }
}
