using IRI.Maptor.Core.Common.Common.JsonConverters;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using System.Text.Json.Serialization;

namespace IRI.Maptor.Core.Spatial.IO.EsriJson;

public class EsriJsonFeature
{
    public EsriJsonGeometry Geometry { get; set; }

    [JsonConverter(typeof(DictionaryStringObjectConverter))]
    public Dictionary<string, object> Attributes { get; set; }

    public Feature<Point> AsFeature(int srid, SrsBase? targetSrs = null)
    {
        //targetSrs = targetSrs ?? SrsBases.GeodeticWgs84;

        //var effectiveSourceSrid = sourceSrid ?? Geometry.SpatialReference.Wkid;

        var geometry = this.Geometry.Parse(srid);

        // features are 2D: Z and M of the geometry are left out here (EsriJsonGeometry.Parse keeps them)
        Geometry<Point> pointGeometry = Geometry<Point>.ConvertFrom(geometry);

        if (targetSrs !=null)
        {
            pointGeometry = pointGeometry.Project(targetSrs);
        }

        return new Feature<Point>()
        {
            Attributes = this.Attributes ?? [],
            TheGeometry = pointGeometry,
        };
    }

}
