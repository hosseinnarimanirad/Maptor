using IRI.Maptor.Core.Common.Attributes;
using IRI.Maptor.Core.Common.Enums;

using Xunit;

namespace IRI.Maptor.Tests.Common;

/// <summary>
/// The geometry type an entity class declares in its [Entity] attribute, looked up by table name: what an
/// application sends with a layer's definition so that the first feature of an empty layer is drawn right.
/// </summary>
public class EntityAttributeGeometryTypeTest
{
    [Entity(TableName = "EntityGeometryTest_Pole", GeometryType = GeometryType.Point)]
    private class Pole { }

    [Entity(TableName = "EntityGeometryTest_Parcel", GeometryType = GeometryType.Polygon)]
    private class Parcel { }

    // no geometry type: not listed
    [Entity(TableName = "EntityGeometryTest_Note")]
    private class Note { }

    // two classes on one table: the name does not say which, so it is left out
    [Entity(TableName = "EntityGeometryTest_Shared", GeometryType = GeometryType.Point)]
    private class SharedA { }

    [Entity(TableName = "EntityGeometryTest_Shared", GeometryType = GeometryType.LineString)]
    private class SharedB { }

    [Fact]
    public void GeometryTypes_AreFoundByTableName_CaseIgnored()
    {
        var types = EntityAttribute.GetGeometryTypesByTable(typeof(EntityAttributeGeometryTypeTest).Assembly);

        Assert.Equal(GeometryType.Point, types["EntityGeometryTest_Pole"]);
        Assert.Equal(GeometryType.Polygon, types["entitygeometrytest_parcel"]);
        Assert.False(types.ContainsKey("EntityGeometryTest_Note"));
        Assert.False(types.ContainsKey("EntityGeometryTest_Shared"));
    }
}
