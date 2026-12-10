using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.ColorBrushes;

namespace IRI.Maptor.Presentation.Wpf.Converters;

public class DataSourceKindToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not DataSourceKind kind)
            return Brushes.Transparent;

        return kind switch
        {
            DataSourceKind.Kmz => ModernUIColors.LimeGreenBrush,
            DataSourceKind.Kml => ModernUIColors.LimeBrush,

            DataSourceKind.Shapefile => ModernUIColors.GreenBrush,

            DataSourceKind.GML => ModernUIColors.TealBrush,

            DataSourceKind.WebApi => ModernUIColors.CyanBrush,
            DataSourceKind.GRPC => ModernUIColors.BlueBrush,

            DataSourceKind.GeoJson => ModernUIColors.IndigoBrush,
            DataSourceKind.TopoJson => ModernUIColors.VioletBrush,

            DataSourceKind.Tsv => ModernUIColors.PinkBrush,
            DataSourceKind.Csv => ModernUIColors.MagentaBrush,

            DataSourceKind.Gpx => ModernUIColors.CrimsonBrush,

            DataSourceKind.ZippedImagePyramid => ModernUIColors.RedBrush,
            DataSourceKind.GeoTiff => ModernUIColors.OrangeBrush,
            DataSourceKind.Dxf => ModernUIColors.AmberBrush,
            DataSourceKind.Dwg => ModernUIColors.AmberBrush,

            //DataSourceKind.EPS => ModernUIColors.YellowBrush,
            DataSourceKind.EsriJson => ModernUIColors.BrownBrush,
            DataSourceKind.MBTiles => ModernUIColors.MauveBrush,
            DataSourceKind.PMTiles => ModernUIColors.MauveBrush,
            DataSourceKind.GeoPackage => ModernUIColors.OliveBrush,
            DataSourceKind.FileGdb => ModernUIColors.YellowBrush,
            // every ModernUIColors brush is taken
            DataSourceKind.GeoParquet => MapAppColors.EmeraldBrush,
            DataSourceKind.Grd => MapAppColors.SiennaBrush,

            DataSourceKind.Other => ModernUIColors.SteelBrush,
            //?? => ModernUIColors.MauveColor,
            DataSourceKind.Worldfile => ModernUIColors.TaupeBrush,


            _ => Brushes.Transparent
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
