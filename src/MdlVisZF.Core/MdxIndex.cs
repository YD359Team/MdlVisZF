using System.Buffers.Binary;
using System.Text;

namespace MdlVisZF.Core;

public readonly record struct MdxChunk(string Tag, long DataOffset, uint Size);

/// <summary>Structural index only. Payloads remain in the caller's stream.</summary>
public sealed class MdxIndex
{
    public uint Version { get; }
    public bool SupportsMeshLayout => Version is 800 or 900 or 1000 or 1100 or 1200 or 1300 or 1400 or 1500 or 1600 or 1700 or 1800;
    public IReadOnlyList<MdxChunk> Chunks { get; }

    private MdxIndex(uint version, List<MdxChunk> chunks)
    {
        Version = version;
        Chunks = chunks.AsReadOnly();
    }

    /// <summary>Reads from the current position through EOF. Leaves the stream open.</summary>
    public static MdxIndex Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("A readable, seekable stream is required.", nameof(source));

        long end = source.Length;
        Span<byte> header = stackalloc byte[8];
        if (end - source.Position < 4)
            throw new InvalidDataException("Missing MDLX signature.");
        source.ReadExactly(header[..4]);
        if (!header[..4].SequenceEqual("MDLX"u8))
            throw new InvalidDataException("Expected a binary MDX file (MDLX).");

        uint? version = null;
        List<MdxChunk> chunks = [];
        while (source.Position < end)
        {
            long offset = source.Position;
            if (end - offset < header.Length)
                throw new InvalidDataException($"Incomplete chunk header at 0x{offset:X}.");
            if (chunks.Count >= 65536)
                throw new InvalidDataException("Inspector limit of 65536 chunks exceeded.");

            source.ReadExactly(header);
            string tag = Encoding.Latin1.GetString(header[..4]);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
            if (size > end - source.Position)
                throw new InvalidDataException($"{tag} at 0x{offset:X} extends past EOF.");

            chunks.Add(new(tag, source.Position, size));
            if (tag == "VERS")
            {
                if (size != 4 || version.HasValue)
                    throw new InvalidDataException($"Invalid or duplicate VERS at 0x{offset:X}.");
                source.ReadExactly(header[..4]);
                version = BinaryPrimitives.ReadUInt32LittleEndian(header);
            }
            else
            {
                source.Position += size;
            }
        }

        return new(version ?? throw new InvalidDataException("Missing VERS chunk."), chunks);
    }
}
