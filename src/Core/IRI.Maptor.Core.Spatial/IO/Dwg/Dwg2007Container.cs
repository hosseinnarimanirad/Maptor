using System.Text;

namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// The file container of DWG 2007, which no other version uses: a compressed file header, a page
/// map and a section map as in 2004, but with 64-bit values, another compression
/// (<see cref="Dwg2007Decompressor"/>) and Reed-Solomon check bytes in every page. The check bytes
/// are left out, not used to repair a damaged file.
/// </summary>
internal sealed class Dwg2007Container : DwgContainer
{
    // a Reed-Solomon block is 255 bytes; what is not data is check bytes
    private const int BlockLength = 255;
    private const int SystemBlockData = 239;
    private const int DataBlockData = 251;

    private const int FileHeaderOffset = 0x80;
    private const int FileHeaderBlocks = 3;
    private const int FileHeaderPrefixLength = 0x20;
    private const int FileHeaderLength = 0x110;

    /// <summary>
    /// Where the pages start; page addresses are counted from here.
    /// </summary>
    private const int PagesOffset = 0x480;

    // a section page is either cut into blocks that follow each other (1) or that are interleaved (4)
    private const long InterleavedEncoding = 4;

    private readonly byte[] _file;

    private readonly Dictionary<long, (long Address, long Size)> _pages = new();

    private readonly Dictionary<string, Section> _sections = new(StringComparer.Ordinal);

    private sealed class Section
    {
        public long Size;
        public bool IsEncrypted;
        public long Encoding;
        public List<(long Offset, long PageId, long DataSize, long CompressedSize)> Pages = new();
    }

    public Dwg2007Container(byte[] file) : base(file, DwgVersion.R2007)
    {
        _file = file;

        var header = ReadFileHeader();
        long Value(int offset) => BitConverter.ToInt64(header, offset);

        ReadPageMap(ReadSystemPage(Value(0x38), compressedSize: Value(0x50), size: Value(0x58), repeatCount: Value(0x18)));

        if (!_pages.TryGetValue(Value(0xC0), out var sectionMap))
            throw new InvalidDataException("The DWG section map is missing.");

        ReadSectionMap(ReadSystemPage(sectionMap.Address, compressedSize: Value(0xB0), size: Value(0xC8), repeatCount: Value(0xD8)));
    }

    public override byte[]? ReadSection(string name)
    {
        if (!_sections.TryGetValue(name, out var section))
            return null;

        if (section.IsEncrypted)
            throw new NotSupportedException("The DWG file is password protected.");

        // the sections that are not interleaved (preview, summary) are not needed by the reader
        if (section.Encoding != InterleavedEncoding)
            throw new NotSupportedException($"The DWG section {name} has an unexpected encoding.");

        var result = new byte[section.Size];

        foreach (var (offset, pageId, dataSize, compressedSize) in section.Pages)
        {
            if (!_pages.TryGetValue(pageId, out var page) || offset < 0 || offset >= result.Length)
                continue;

            CheckSize(dataSize);
            CheckSize(compressedSize);

            int blockCount = CountBlocks(Align8(compressedSize), DataBlockData);
            var packed = Deinterleave(PagesOffset + page.Address, blockCount, DataBlockData);
            var data = Unpack(packed, 0, (int)compressedSize, (int)dataSize);

            Buffer.BlockCopy(data, 0, result, (int)offset, (int)Math.Min(data.Length, result.Length - offset));
        }

        return result;
    }

    /// <summary>
    /// Three interleaved blocks: a check value, a key, a second check value, the compressed size
    /// (negative when the header is not compressed), then the header itself.
    /// </summary>
    private byte[] ReadFileHeader()
    {
        var packed = Deinterleave(FileHeaderOffset, FileHeaderBlocks, SystemBlockData);

        int compressedSize = BitConverter.ToInt32(packed, 0x18);

        if (compressedSize == int.MinValue || Math.Abs(compressedSize) > packed.Length - FileHeaderPrefixLength)
            throw new InvalidDataException("The DWG file header is damaged.");

        var header = new byte[FileHeaderLength];

        if (compressedSize < 0)
            Buffer.BlockCopy(packed, FileHeaderPrefixLength, header, 0, Math.Min(-compressedSize, header.Length));
        else
            Dwg2007Decompressor.Decompress(packed, FileHeaderPrefixLength, compressedSize, header);

        // the header starts with its own size, always 0x70
        if (BitConverter.ToInt64(header, 0) != 0x70)
            throw new InvalidDataException("The DWG file header is damaged.");

        return header;
    }

    /// <summary>
    /// A page of the container itself. Its data is written <paramref name="repeatCount"/> times over,
    /// so that a damaged copy can be replaced; the first copy is read.
    /// </summary>
    private byte[] ReadSystemPage(long address, long compressedSize, long size, long repeatCount)
    {
        CheckSize(compressedSize);
        CheckSize(size);
        CheckSize(repeatCount);

        int blockCount = CountBlocks(Align8(compressedSize) * repeatCount, SystemBlockData);
        var packed = Deinterleave(PagesOffset + address, blockCount, SystemBlockData);

        return Unpack(packed, 0, (int)compressedSize, (int)size);
    }

    /// <summary>
    /// The page map lists every page of the file as (size, id); pages follow each other. A
    /// negative id is a gap.
    /// </summary>
    private void ReadPageMap(byte[] map)
    {
        long address = 0;

        for (int position = 0; position + 16 <= map.Length; position += 16)
        {
            long size = BitConverter.ToInt64(map, position);
            long id = BitConverter.ToInt64(map, position + 8);

            if (id > 0)
                _pages[id] = (address, size);

            address += size;
        }
    }

    private void ReadSectionMap(byte[] map)
    {
        int position = 0;

        while (position + 0x40 <= map.Length)
        {
            var section = new Section
            {
                Size = BitConverter.ToInt64(map, position),
                IsEncrypted = BitConverter.ToInt64(map, position + 0x10) == 1,
                Encoding = BitConverter.ToInt64(map, position + 0x30),
            };

            long nameLength = BitConverter.ToInt64(map, position + 0x20); // in bytes
            long pageCount = BitConverter.ToInt64(map, position + 0x38);

            position += 0x40;

            if (nameLength < 0 || nameLength > map.Length - position)
                throw new InvalidDataException("A DWG section has an invalid name.");

            var name = Encoding.Unicode.GetString(map, position, (int)nameLength).TrimEnd('\0');

            position += (int)nameLength;

            for (long p = 0; p < pageCount && position + 0x38 <= map.Length; p++)
            {
                // the page's own size, and two check values after these, are not needed
                section.Pages.Add((
                    BitConverter.ToInt64(map, position),
                    BitConverter.ToInt64(map, position + 0x10),
                    BitConverter.ToInt64(map, position + 0x18),
                    BitConverter.ToInt64(map, position + 0x20)));

                position += 0x38;
            }

            if (name.Length == 0)
                continue;

            CheckSectionSize(section.Size);
            _sections[name] = section;
        }
    }

    /// <summary>
    /// The data bytes of a run of interleaved blocks: byte j of block i is at i + j × (number of
    /// blocks), and the check bytes, the last ones of each block, are left out.
    /// </summary>
    private byte[] Deinterleave(long address, int blockCount, int dataLength)
    {
        if (address < 0 || address + (long)blockCount * BlockLength > _file.Length)
            throw new InvalidDataException("A DWG page lies outside the file.");

        var result = new byte[blockCount * dataLength];
        int target = 0;

        for (int block = 0; block < blockCount; block++)
        {
            int source = (int)address + block;

            for (int i = 0; i < dataLength; i++, source += blockCount)
                result[target++] = _file[source];
        }

        return result;
    }

    /// <summary>
    /// A page that would not get smaller is stored as it is.
    /// </summary>
    private static byte[] Unpack(byte[] packed, int offset, int compressedSize, int size)
    {
        var result = new byte[size];

        if (compressedSize < size)
            Dwg2007Decompressor.Decompress(packed, offset, compressedSize, result);
        else
            Buffer.BlockCopy(packed, offset, result, 0, size);

        return result;
    }

    private static long Align8(long size) => (size + 7) & ~7L;

    private static int CountBlocks(long size, int dataLength) => checked((int)((size + dataLength - 1) / dataLength));

    /// <summary>
    /// A page is held whole in the file, or is a compressed part of one section: far below this limit.
    /// </summary>
    private static void CheckSize(long size)
    {
        if (size < 0 || size > 1 << 28)
            throw new InvalidDataException("A DWG page has an invalid size.");
    }

    private static void CheckSectionSize(long size)
    {
        if (size < 0 || size > int.MaxValue)
            throw new InvalidDataException("A DWG section has an invalid size.");
    }
}
