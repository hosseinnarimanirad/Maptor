using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;
using IRI.Maptor.Core.SpatialReferenceSystem;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// What an import into a layer starts from: the layer's fields an import may fill (<see cref="LayerImportFields"/>)
/// and the source column proposed for each (<see cref="ImportFieldMatcher"/>). Made-up fields only.
/// </summary>
public class LayerImportFieldsTest
{
    private static Field F(string name, FieldDataType type, bool nullable = true, bool canWrite = true, string? alias = null)
        => new() { Name = name, DataType = type, IsNullable = nullable, CanWrite = canWrite, Alias = alias };

    [Fact]
    public void Fields_LeaveOutTheKey_UnwritableBinaryUnknownAndNamedColumns()
    {
        var fields = LayerImportFields.FromFields(new[]
        {
            F("Id", FieldDataType.Integer, nullable: false),
            F("Name", FieldDataType.Text),
            F("Locked", FieldDataType.Text, canWrite: false),
            F("Shape", FieldDataType.Binary),
            F("Other", FieldDataType.Unknown),
            F("CreatedAt", FieldDataType.DateTime),
            F("Height", FieldDataType.Double),
        }, new[] { "createdat" });

        Assert.Equal(new[] { "Name", "Height" }, fields.Select(f => f.Name).ToArray());
    }

    [Fact]
    public void Fields_KeepTypeLengthAliasAndDomain()
    {
        var domain = FieldDomain.FromValues(new object?[] { "a", "b" })!;

        var field = Assert.Single(LayerImportFields.FromFields(new[]
        {
            new Field { Name = "Kind", Alias = "The kind", DataType = FieldDataType.Text, Length = 20, IsNullable = true, Domain = domain },
        }));

        Assert.Equal("The kind", field.Alias);
        Assert.Equal(FieldDataType.Text, field.DataType);
        Assert.Equal(20, field.Length);
        Assert.False(field.IsRequired);
        Assert.Same(domain, field.Domain);
    }

    [Fact]
    public void Fields_ANumberThatCannotBeEmptyStartsAtZero_ADateStaysRequired()
    {
        var fields = LayerImportFields.FromFields(new[]
        {
            F("Count", FieldDataType.Integer, nullable: false),
            F("Active", FieldDataType.Boolean, nullable: false),
            F("Built", FieldDataType.DateTime, nullable: false),
        });

        Assert.All(fields, f => Assert.True(f.IsRequired));
        Assert.Equal(0, fields[0].DefaultValue);
        Assert.Equal(false, fields[1].DefaultValue);
        Assert.Null(fields[2].DefaultValue);
    }

    [Fact]
    public void Match_TheSameNameWins_AndAColumnIsUsedOnce()
    {
        var fields = new[]
        {
            new ImportField { Name = "Title", Alias = "Code" },     // its alias is another field's name
            new ImportField { Name = "Code" },
        };

        var mappings = ImportFieldMatcher.Match(fields, new[] { new Field { Name = "CODE" } });

        Assert.Null(mappings[0].SourceName);
        Assert.Equal("CODE", mappings[1].SourceName);
    }

    [Fact]
    public void Match_ByAlias_IgnoringCaseSpacingAndArabicLetters()
    {
        var fields = new[]
        {
            new ImportField { Name = "TowerKind", Alias = "نوع  برج" },
            new ImportField { Name = "Owner", Alias = "مالک" },
            new ImportField { Name = "Height" },
        };

        var mappings = ImportFieldMatcher.Match(fields, new[]
        {
            new Field { Name = "f1", Alias = "نوع برج" },
            new Field { Name = "مالك" },                             // Arabic ك, as a column name
            new Field { Name = "Width" },
        });

        Assert.Equal(new[] { "f1", "مالك", null }, mappings.Select(m => m.SourceName).ToArray());
    }

    [Fact]
    public void Match_AFieldWithADomainIsMappedWithIt()
    {
        var domain = FieldDomain.FromValues(new object?[] { "a", "b" })!;

        var mapping = Assert.Single(ImportFieldMatcher.Match(new[] { new ImportField { Name = "Kind", Domain = domain } }, new[] { new Field { Name = "Kind" } }));

        Assert.Same(domain, mapping.Domain);
    }
}
