using System.Text;

namespace IRI.Maptor.Core.Spatial.IO.Dwg;

/// <summary>
/// The file container shared by DWG 2004, 2010, 2013 and 2018: an encrypted file header, a page
/// map (where every page is), a section map (which pages make up each named section) and
/// compressed pages. Its one job is to hand out the bytes of a named section; it knows nothing
/// of what the sections hold.
/// </summary>
internal sealed class Dwg2004Container : DwgContainer
{
    private const int FileHeaderDataOffset = 0x80;
    private const int FileHeaderDataLength = 0x6C;
    private const int DataPageHeaderLength = 0x20;
    private const int SystemPageHeaderLength = 0x14;
    private const uint PageMapType = 0x41630E3B;
    private const uint SectionMapType = 0x4163003B;

    private readonly byte[] _file;

    private readonly Dictionary<int, long> _pageAddresses = new();

    private readonly Dictionary<string, Section> _sections = new(StringComparer.Ordinal);

    private sealed class Section
    {
        public long Size;
        public int PageSize;
        public bool IsCompressed;
        public bool IsEncrypted;
        public List<(int PageNumber, int DataSize, long StartOffset)> Pages = new();
    }

    public Dwg2004Container(byte[] file, DwgVersion version) : base(file, version)
    {
        _file = file;

        var header = DecryptFileHeader();

        long pageMapAddress = BitConverter.ToInt64(header, 0x54) + 0x100;
        int sectionMapId = BitConverter.ToInt32(header, 0x5C);

        ReadPageMap(pageMapAddress);
        ReadSectionMap(sectionMapId);
    }

    public override byte[]? ReadSection(string name)
    {
        if (!_sections.TryGetValue(name, out var section))
            return null;

        if (section.IsEncrypted)
            throw new NotSupportedException("The DWG file is password protected.");

        var result = new byte[section.Size];
        var page = new byte[section.PageSize];

        foreach (var (pageNumber, dataSize, startOffset) in section.Pages)
        {
            if (!_pageAddresses.TryGetValue(pageNumber, out var address) || startOffset < 0 || startOffset >= result.Length)
                continue;

            int dataStart = checked((int)address + DataPageHeaderLength);

            if (dataStart + dataSize > _file.Length)
                throw new InvalidDataException("A DWG section page lies outside the file.");

            // a page holds only as much of the section as is left after its start
            int length = (int)Math.Min(section.PageSize, result.Length - startOffset);

            if (section.IsCompressed)
            {
                Array.Clear(page, 0, page.Length);
                Dwg2004Decompressor.Decompress(_file, dataStart, dataSize, page);
                Buffer.BlockCopy(page, 0, result, (int)startOffset, length);
            }
            else
            {
                Buffer.BlockCopy(_file, dataStart, result, (int)startOffset, Math.Min(length, dataSize));
            }
        }

        return result;
    }

    /// <summary>
    /// The 0x6C bytes at 0x80 are XORed with a fixed sequence made by a small random number generator.
    /// </summary>
    private byte[] DecryptFileHeader()
    {
        var header = new byte[FileHeaderDataLength];
        int seed = 1;

        for (int i = 0; i < FileHeaderDataLength; i++)
        {
            unchecked
            {
                seed *= 0x343FD;
                seed += 0x269EC3;
            }

            header[i] = (byte)(_file[FileHeaderDataOffset + i] ^ (byte)(seed >> 16));
        }

        if (Encoding.ASCII.GetString(header, 0, 11) != "AcFssFcAJMB")
            throw new InvalidDataException("The DWG file header is damaged.");

        return header;
    }

    private byte[] ReadSystemPage(long address, uint expectedType)
    {
        if (address < 0 || address + SystemPageHeaderLength > _file.Length)
            throw new InvalidDataException("A DWG system page lies outside the file.");

        int offset = (int)address;

        if (BitConverter.ToUInt32(_file, offset) != expectedType)
            throw new InvalidDataException("A DWG system page has an unexpected type.");

        int decompressedSize = BitConverter.ToInt32(_file, offset + 4);
        int compressedSize = BitConverter.ToInt32(_file, offset + 8);
        int compressionType = BitConverter.ToInt32(_file, offset + 12);

        if (decompressedSize < 0 || compressedSize < 0 || offset + SystemPageHeaderLength + compressedSize > _file.Length)
            throw new InvalidDataException("A DWG system page has an invalid size.");

        var result = new byte[decompressedSize];

        if (compressionType == 2)
            Dwg2004Decompressor.Decompress(_file, offset + SystemPageHeaderLength, compressedSize, result);
        else
            Buffer.BlockCopy(_file, offset + SystemPageHeaderLength, result, 0, Math.Min(decompressedSize, compressedSize));

        return result;
    }

    /// <summary>
    /// The page map lists every page of the file as (number, size); pages follow each other from
    /// 0x100. A negative number is a gap, followed by 16 more bytes.
    /// </summary>
    private void ReadPageMap(long pageMapAddress)
    {
        var map = ReadSystemPage(pageMapAddress, PageMapType);

        long address = 0x100;
        int position = 0;

        while (position + 8 <= map.Length)
        {
            int number = BitConverter.ToInt32(map, position);
            int size = BitConverter.ToInt32(map, position + 4);
            position += 8;

            if (number >= 0)
                _pageAddresses[number] = address;
            else
                position += 16;

            address += size;
        }
    }

    private void ReadSectionMap(int sectionMapId)
    {
        if (!_pageAddresses.TryGetValue(sectionMapId, out var address))
            throw new InvalidDataException("The DWG section map is missing.");

        var map = ReadSystemPage(address, SectionMapType);

        int count = BitConverter.ToInt32(map, 0);
        int position = 0x14;

        for (int i = 0; i < count && position + 0x60 <= map.Length; i++)
        {
            var section = new Section
            {
                Size = BitConverter.ToInt64(map, position),
                PageSize = BitConverter.ToInt32(map, position + 0x0C),
                IsCompressed = BitConverter.ToInt32(map, position + 0x14) == 2,
                IsEncrypted = BitConverter.ToInt32(map, position + 0x1C) == 1,
            };

            int pageCount = BitConverter.ToInt32(map, position + 0x08);

            int nameLength = 0;
            while (nameLength < 64 && map[position + 0x20 + nameLength] != 0)
                nameLength++;

            var name = Encoding.ASCII.GetString(map, position + 0x20, nameLength);

            position += 0x60;

            for (int p = 0; p < pageCount && position + 16 <= map.Length; p++)
            {
                section.Pages.Add((
                    BitConverter.ToInt32(map, position),
                    BitConverter.ToInt32(map, position + 4),
                    BitConverter.ToInt64(map, position + 8)));

                position += 16;
            }

            if (section.Size < 0 || section.Size > int.MaxValue || section.PageSize <= 0)
                throw new InvalidDataException("A DWG section has an invalid size.");

            if (name.Length > 0)
                _sections[name] = section;
        }
    }
}
