using System.Text;

namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// DWG format versions, by the number in the "AC10xx" tag at the start of the file.
/// </summary>
internal enum DwgVersion
{
    R2004 = 1018,
    R2007 = 1021,
    R2010 = 1024,
    R2013 = 1027,
    R2018 = 1032,
}

/// <summary>
/// An opened DWG file, seen as named sections of bytes. Its one job is to pick the container that
/// fits the version of the file; how the sections are packed is known to the derived classes, and
/// what they hold is known to neither.
/// </summary>
internal abstract class DwgContainer
{
    public const string ObjectsSection = "AcDb:AcDbObjects";
    public const string HandlesSection = "AcDb:Handles";
    public const string ClassesSection = "AcDb:Classes";

    // what is before it (version tag, code page, ...) is laid out the same in every version
    private const int PlainHeaderLength = 0x100;

    public DwgVersion Version { get; }

    /// <summary>
    /// The DWG code page number of the drawing (30 = ANSI 1252, ...); the text encoding of 2004 files.
    /// </summary>
    public int CodePage { get; }

    /// <summary>
    /// The maintenance release of the version; some sections hold four more bytes when it is above 3.
    /// </summary>
    public int MaintenanceVersion { get; }

    protected DwgContainer(byte[] file, DwgVersion version)
    {
        Version = version;
        CodePage = BitConverter.ToInt16(file, 0x13);
        MaintenanceVersion = file[0x0B];
    }

    /// <summary>
    /// The decompressed bytes of a section, or null when the file has no such section.
    /// </summary>
    public abstract byte[]? ReadSection(string name);

    /// <summary>
    /// Reads the version tag of a DWG file; null when the bytes are not a DWG file.
    /// </summary>
    public static int? ReadVersionNumber(byte[] file)
    {
        if (file.Length < 6 || file[0] != (byte)'A' || file[1] != (byte)'C')
            return null;

        return int.TryParse(Encoding.ASCII.GetString(file, 2, 4), out var number) ? number : null;
    }

    public static bool IsSupported(byte[] file) =>
        ReadVersionNumber(file) is { } number && Enum.IsDefined(typeof(DwgVersion), number);

    public static DwgContainer Open(byte[] file)
    {
        var number = ReadVersionNumber(file)
            ?? throw new InvalidDataException("Not a DWG file.");

        if (number < (int)DwgVersion.R2004)
            throw new NotSupportedException($"DWG files older than 2004 (AC{number}) are not supported. Save the drawing as 2004 or later, or as DXF.");

        if (!IsSupported(file))
            throw new NotSupportedException($"DWG version AC{number} is not supported.");

        if (file.Length < PlainHeaderLength)
            throw new InvalidDataException("The DWG file is too short.");

        var version = (DwgVersion)number;

        return version == DwgVersion.R2007
            ? new Dwg2007Container(file)
            : new Dwg2004Container(file, version);
    }
}
