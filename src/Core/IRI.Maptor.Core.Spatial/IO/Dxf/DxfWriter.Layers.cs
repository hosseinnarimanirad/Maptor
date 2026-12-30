using System.Globalization;
using System.Text;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Cad;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.Dxf;

// Several named layers, with texts, in one drawing
public partial class DxfWriter
{
    private const string DefaultLayerName = "0";

    private const int MaxLayerNameLength = 255;

    // an MTEXT is written in pieces of at most this many characters
    private const int MaxTextPieceLength = 250;

    // the "Standard" text style is an AutoCAD line font without Persian or Arabic letters
    private const string TextStyleName = "Maptor";
    private const string TextStyleFont = "arial.ttf";

    /// <summary>
    /// Writes the layers into one DXF drawing; see <see cref="Write(IReadOnlyList{DxfLayer})"/>.
    /// </summary>
    public static async Task WriteToFileAsync(IReadOnlyList<DxfLayer> layers, string filePath)
    {
        await File.WriteAllTextAsync(filePath, Write(layers));
    }

    /// <summary>
    /// One DXF drawing holding every layer under its own name and color. All shapes must be in the same
    /// coordinate system, which is written into the drawing. An empty layer is kept.
    /// </summary>
    /// <exception cref="ArgumentException">The shapes are in different coordinate systems.</exception>
    public static string Write(IReadOnlyList<DxfLayer> layers)
    {
        if (layers == null)
            throw new ArgumentNullException(nameof(layers));

        var shapes = layers.SelectMany(l => l.Shapes).Select(s => s.Geometry).ToList();

        if (shapes.Select(g => g.Srid).Distinct().Count() > 1)
            throw new ArgumentException("All shapes of a DXF drawing must be in the same coordinate system.", nameof(layers));

        int srid = shapes.FirstOrDefault()?.Srid ?? 0;

        // the texts count for the extent of the drawing too
        var extentOf = shapes.Concat(layers.SelectMany(l => l.Texts)
            .Select(t => CadGeometryFactory.Point(t.Position.X, t.Position.Y, srid)));

        var names = GetLayerNames(layers);

        return WriteDocument(extentOf, srid > 0 ? srid : null, names.Zip(layers, (name, layer) => (name, layer.Color)).ToList(), sb =>
        {
            for (int i = 0; i < layers.Count; i++)
            {
                foreach (var shape in layers[i].Shapes)
                    WriteGeometryWithPointer(sb, shape.Geometry, shape.Style, names[i]);

                foreach (var text in layers[i].Texts)
                    WriteText(sb, text, names[i]);
            }
        });
    }

    /// <summary>
    /// The names as a CAD program accepts them: without &lt; &gt; / \ " : ; ? * | , = ` and control characters,
    /// not empty, not longer than 255 characters, and different from each other (whatever the case) and from layer 0.
    /// </summary>
    private static List<string> GetLayerNames(IReadOnlyList<DxfLayer> layers)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { DefaultLayerName };
        var result = new List<string>(layers.Count);

        foreach (var layer in layers)
        {
            var name = new string((layer.Name ?? string.Empty)
                .Select(c => char.IsControl(c) || "<>/\\\":;?*|,=`".IndexOf(c) >= 0 ? '_' : c).ToArray()).Trim();

            if (name.Length == 0)
                name = "Layer";

            var candidate = Shorten(name, string.Empty);

            for (int number = 2; !used.Add(candidate); number++)
                candidate = Shorten(name, "_" + number.ToString(CultureInfo.InvariantCulture));

            result.Add(candidate);
        }

        return result;
    }

    private static string Shorten(string name, string suffix) =>
        name.Length + suffix.Length <= MaxLayerNameLength ? name + suffix : name.Substring(0, MaxLayerNameLength - suffix.Length) + suffix;

    private static void WriteLayerRecord(StringBuilder sb, string name, RgbColor? color)
    {
        WriteCode(sb, "0", "LAYER");
        WriteCode(sb, "5", GetNextHandle());
        WriteCode(sb, "330", HANDLE_LAYER_TABLE);
        WriteCode(sb, "100", "AcDbSymbolTableRecord");
        WriteCode(sb, "100", "AcDbLayerTableRecord");
        WriteCode(sb, "2", DxfEncoding.Encode(name));
        WriteCode(sb, "70", "0");

        // a program that does not know true colors takes the nearest of the 255 numbered ones
        WriteCode(sb, "62", (color is { } c ? DxfAciColor.FromRgb(c.R, c.G, c.B) : 7).ToString(CultureInfo.InvariantCulture));

        if (color != null)
            WriteCode(sb, "420", color.Value.ToDxfTrueColor().ToString(CultureInfo.InvariantCulture));

        WriteCode(sb, "6", "CONTINUOUS");
        WriteCode(sb, "370", "-3");
    }

    private static void WriteTextStyleRecord(StringBuilder sb)
    {
        WriteCode(sb, "0", "STYLE");
        WriteCode(sb, "5", GetNextHandle());
        WriteCode(sb, "330", HANDLE_STYLE_TABLE);
        WriteCode(sb, "100", "AcDbSymbolTableRecord");
        WriteCode(sb, "100", "AcDbTextStyleTableRecord");
        WriteCode(sb, "2", TextStyleName);
        WriteCode(sb, "70", "0");
        WriteCode(sb, "40", "0.0");
        WriteCode(sb, "41", "1.0");
        WriteCode(sb, "50", "0.0");
        WriteCode(sb, "71", "0");
        WriteCode(sb, "42", "2.5");
        WriteCode(sb, "3", TextStyleFont);
        WriteCode(sb, "4", "");
    }

    private static void WriteText(StringBuilder sb, DxfText text, string layerName)
    {
        if (string.IsNullOrWhiteSpace(text.Text))
            return;

        WriteEntityStart(sb, "MTEXT", text.Color is { } color ? new DxfColorInfo(color) : null, layerName);

        WriteCode(sb, "100", "AcDbMText");
        WriteCode(sb, "10", Number(text.Position.X));
        WriteCode(sb, "20", Number(text.Position.Y));
        WriteCode(sb, "30", "0.0");
        WriteCode(sb, "40", Number(text.Height));
        WriteCode(sb, "41", "0.0"); // no wrapping
        WriteCode(sb, "71", "5");   // the position is the middle of the text
        WriteCode(sb, "72", "5");   // drawing direction of the style

        var pieces = SplitText(text.Text);

        for (int i = 0; i < pieces.Count; i++)
            WriteCode(sb, i == pieces.Count - 1 ? "1" : "3", pieces[i]);

        WriteCode(sb, "7", TextStyleName);
        WriteCode(sb, "50", Number(text.RotationDegrees));
    }

    /// <summary>
    /// The text as MTEXT holds it (its own special characters escaped, \P for a new line), cut into
    /// pieces that never split an escape.
    /// </summary>
    private static List<string> SplitText(string text)
    {
        var pieces = new List<string>();
        var current = new StringBuilder();

        foreach (char c in text.Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n'))
        {
            string code = c switch
            {
                '\n' => @"\P",
                '\\' => @"\\",
                '{' => @"\{",
                '}' => @"\}",
                _ when char.IsControl(c) => " ",
                _ => DxfEncoding.Encode(c.ToString()),
            };

            if (current.Length + code.Length > MaxTextPieceLength)
            {
                pieces.Add(current.ToString());
                current.Clear();
            }

            current.Append(code);
        }

        pieces.Add(current.ToString());

        return pieces;
    }

    private static string Number(double value) => value.ToString("F14", CultureInfo.InvariantCulture);

    private static void WriteCode(StringBuilder sb, string groupCode, string value)
    {
        sb.AppendLine(groupCode);
        sb.AppendLine(value);
    }
}
