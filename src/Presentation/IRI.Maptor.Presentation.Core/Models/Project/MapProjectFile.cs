using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IRI.Maptor.Presentation.Core.Models.Project;

/// <summary>
/// Reads and writes map project files (*.mtproj). Uses its own pinned
/// <see cref="JsonSerializerOptions"/> so the on-disk format stays stable
/// independently of application-wide serializer defaults.
/// </summary>
public static class MapProjectFile
{
    public const string Extension = "mtproj";

    public const int SupportedFormatVersion = 1;

    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // local file format; keep embedded SLD XML / GeoJSON human-readable
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static MapProject? Load(string path)
    {
        var json = File.ReadAllText(path);

        return JsonSerializer.Deserialize<MapProject>(json, _options);
    }

    /// <summary>
    /// Writes the project beside <paramref name="path"/> first and puts it in place only once it is
    /// complete, so a save that fails half way (a full disk, a crash) leaves the project that was there.
    /// </summary>
    public static void Save(string path, MapProject project)
    {
        var json = JsonSerializer.Serialize(project, _options);

        // in the same folder: moving it into place is then a rename, not a second copy
        var unfinished = path + ".saving";

        try
        {
            File.WriteAllText(unfinished, json);

            File.Move(unfinished, path, overwrite: true);
        }
        catch
        {
            TryDelete(unfinished);

            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // the save has already failed and its error is the one to report
        }
    }
}
