using System;
using System.Collections.Generic;
using System.Text;

namespace IRI.Maptor.Core.Common.Attributes;

[AttributeUsage(AttributeTargets.Class)]
public class EntityAttribute : Attribute
{
    public string Alias { get; set; }

    public string Schema { get; set; }

    public string TableName { get; set; }

    /// <summary>
    /// The kind of geometry the entity's layer holds (Point, LineString or Polygon). Not set (or None) when the
    /// entity has no geometry or its layer holds more than one kind. An empty layer has no feature to tell its
    /// kind, so this is where an application reads what to draw first.
    /// </summary>
    public IRI.Maptor.Core.Common.Enums.GeometryType GeometryType { get; set; }

    /// <summary>
    /// The geometry type of every entity class of an assembly that declares one, by table name (case ignored).
    /// A table name used by two classes is left out.
    /// </summary>
    public static IReadOnlyDictionary<string, IRI.Maptor.Core.Common.Enums.GeometryType> GetGeometryTypesByTable(System.Reflection.Assembly assembly)
    {
        var result = new Dictionary<string, IRI.Maptor.Core.Common.Enums.GeometryType>(StringComparer.OrdinalIgnoreCase);

        var repeated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in assembly.GetTypes())
        {
            if (Attribute.GetCustomAttribute(type, typeof(EntityAttribute), false) is not EntityAttribute entity ||
                string.IsNullOrWhiteSpace(entity.TableName) ||
                entity.GeometryType == default || entity.GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.None)
                continue;

            if (repeated.Contains(entity.TableName))
                continue;

            if (result.Remove(entity.TableName))
                repeated.Add(entity.TableName);
            else
                result[entity.TableName] = entity.GeometryType;
        }

        return result;
    }
	 
}
