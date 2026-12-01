using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>
/// Reads the features of a GML document: a feature collection as GDAL, GeoServer and other WFS servers write
/// it, in GML 2, 3.1 or 3.2. Features are the children of <c>featureMember</c>, <c>featureMembers</c> or
/// (WFS 2.0) <c>member</c> elements. In each feature the first property that holds a GML geometry is the
/// geometry and every property with plain text is an attribute (as text: the types are in the application
/// schema, which is not read). Features without a geometry are left out.
/// </summary>
public static class GmlFeatureReader
{
    /// <summary>The features of the file; see <see cref="Parse"/>.</summary>
    public static List<Feature<Point>> ReadFile(string filePath, int fallbackSrid = 0)
    {
        using var stream = File.OpenRead(filePath);

        return Read(XDocument.Load(stream), fallbackSrid);
    }

    /// <summary>
    /// The features of a GML document. Each geometry takes its SRID from its own <c>srsName</c>, else from the
    /// srsName of the collection's envelope, else <paramref name="fallbackSrid"/>; with no fallback (0) it takes
    /// the first srsName of the document, the one <see cref="FindSrid"/> reports. Geometries are 2D.
    /// </summary>
    /// <exception cref="FormatException">The text is not XML, or a geometry cannot be read.</exception>
    public static List<Feature<Point>> Parse(string gml, int fallbackSrid = 0)
    {
        try
        {
            return Read(XDocument.Parse(gml), fallbackSrid);
        }
        catch (System.Xml.XmlException ex)
        {
            throw new FormatException($"Failed to parse GML: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// The SRID the features of the file name, or 0 when no geometry and no envelope of the collection has
    /// an srsName with an EPSG code. Only the start of the file is read up to the first srsName.
    /// </summary>
    public static int FindSrid(string filePath)
    {
        using var reader = System.Xml.XmlReader.Create(filePath, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore });

        while (reader.Read())
        {
            if (reader.NodeType != System.Xml.XmlNodeType.Element)
                continue;

            var srsName = reader.GetAttribute("srsName");

            if (!string.IsNullOrWhiteSpace(srsName))
                return GmlGeometryReader.ParseSrid(srsName);
        }

        return 0;
    }

    private static List<Feature<Point>> Read(XDocument document, int fallbackSrid)
    {
        var result = new List<Feature<Point>>();

        var root = document.Root;

        if (root is null)
            return result;

        var collectionSrsName = root.Elements()
            .Where(e => e.Name.LocalName == "boundedBy")
            .Elements()
            .Select(e => (string?)e.Attribute("srsName"))
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

        // no srsName on the collection and no fallback: the first srsName of the file, which is what FindSrid
        // reports, so a file that FindSrid gives an SRID for never has a geometry without one
        if (collectionSrsName is null && fallbackSrid <= 0)
        {
            var firstSrsName = root.Descendants()
                .Select(e => (string?)e.Attribute("srsName"))
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

            if (GmlGeometryReader.ParseSrid(firstSrsName) > 0)
                collectionSrsName = firstSrsName;
        }

        foreach (var feature in FindFeatures(root))
        {
            var read = ReadFeature(feature, fallbackSrid, collectionSrsName);

            if (read is not null)
                result.Add(read);
        }

        return result;
    }

    private static IEnumerable<XElement> FindFeatures(XElement root)
    {
        foreach (var member in root.Descendants())
        {
            switch (member.Name.LocalName)
            {
                case "featureMember":
                case "member":
                case "featureMembers":
                    // a feature collection nested in a member (WFS 2.0 additionalObjects) is not followed
                    foreach (var feature in member.Elements())
                        yield return feature;
                    break;
            }
        }
    }

    private static Feature<Point>? ReadFeature(XElement feature, int fallbackSrid, string? collectionSrsName)
    {
        Geometry<Point>? geometry = null;

        var attributes = new Dictionary<string, object>();

        foreach (var property in feature.Elements())
        {
            var name = property.Name.LocalName;

            // the envelope of the feature, not a property
            if (name == "boundedBy")
                continue;

            var geometryElement = property.Elements().FirstOrDefault(GmlGeometryReader.IsGeometryElement);

            if (geometryElement is not null)
            {
                // the srsName of the geometry wins, then the collection's, then the fallback SRID ("EPSG:n" is
                // longitude first, so a fallback never swaps the axes)
                geometry ??= Geometry<Point>.ConvertFrom(GmlGeometryReader.ReadElement(geometryElement, 0, collectionSrsName ?? SridAsSrsName(fallbackSrid)));

                continue;
            }

            if (!property.HasElements && !attributes.ContainsKey(name))
                attributes[name] = property.Value;
        }

        if (geometry is null || geometry.IsNullOrEmpty())
            return null;

        return new Feature<Point>(geometry, attributes);
    }

    private static string? SridAsSrsName(int srid) => srid > 0 ? $"EPSG:{srid}" : null;
}
