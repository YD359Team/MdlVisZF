using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public sealed record Geoset(ReadOnlyMemory<Vector3> Positions, ReadOnlyMemory<ushort> Indices,
    uint MaterialId, int LevelOfDetail)
{
    public ReadOnlyMemory<Vector2> UV { get; init; }
    internal long PositionOffset { get; init; }
}

/// <summary>Reads static triangles only. Animation and skinning payloads stay in the file.</summary>
public static class MdxGeometry
{
    public static IReadOnlyList<Geoset> Read(Stream source, MdxIndex index)
    {
        if (index.Version is not (800 or 900 or 1000 or 1100))
            throw new InvalidDataException($"No geometry reader for version {index.Version}.");

        using var reader = new BinaryReader(source, Encoding.UTF8, leaveOpen: true);
        List<Geoset> meshes = [];
        int remainingVertices = 1_000_000, remainingIndices = 3_000_000;
        foreach (var chunk in index.Chunks.Where(c => c.Tag == "GEOS"))
        {
            long end = chunk.DataOffset + chunk.Size;
            if (end > source.Length) throw new InvalidDataException("Truncated GEOS.");
            source.Position = chunk.DataOffset;
            while (source.Position < end)
            {
                long start = source.Position;
                if (end - start < 4 || meshes.Count >= 4096)
                    throw new InvalidDataException($"Incomplete header or geoset limit at 0x{start:X}.");
                uint size = reader.ReadUInt32();
                if (size < 4 || size > end - start)
                    throw new InvalidDataException($"Invalid geoset size at 0x{start:X}.");
                long limit = start + size;

                void Require(long bytes)
                {
                    if (bytes > limit - source.Position)
                        throw new InvalidDataException($"Geoset boundary at 0x{source.Position:X}.");
                }

                int Count(string tag, int stride, int max = int.MaxValue)
                {
                    Require(8);
                    if (Encoding.Latin1.GetString(reader.ReadBytes(4)) != tag)
                        throw new InvalidDataException($"Expected {tag} at 0x{source.Position - 4:X}.");
                    uint count = reader.ReadUInt32();
                    if (count > max) throw new InvalidDataException($"{tag} exceeds preview limits.");
                    Require((long)count * stride);
                    return (int)count;
                }

                void Skip(string tag, int stride)
                {
                    int count = Count(tag, stride);
                    source.Position += (long)count * stride;
                }

                int vertices = Count("VRTX", 12, remainingVertices);
                long positionOffset = source.Position;
                remainingVertices -= vertices;
                var positions = new Vector3[vertices];
                for (int i = 0; i < vertices; i++)
                {
                    var p = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z))
                        throw new InvalidDataException($"Non-finite position in geoset {meshes.Count}.");
                    positions[i] = p;
                }
                Skip("NRMS", 12);
                int groups = Count("PTYP", 4, 65536);
                for (int i = 0; i < groups; i++)
                    if (reader.ReadUInt32() != 4)
                        throw new InvalidDataException("Only triangle lists are supported.");
                if (Count("PCNT", 4) != groups)
                    throw new InvalidDataException("Inconsistent primitive group count.");
                long expected = 0;
                for (int i = 0; i < groups; i++)
                {
                    uint count = reader.ReadUInt32();
                    if (count % 3 != 0) throw new InvalidDataException("Incomplete triangle.");
                    expected += count;
                }
                int length = Count("PVTX", 2, remainingIndices);
                if (length != expected) throw new InvalidDataException("PCNT and PVTX disagree.");
                remainingIndices -= length;
                var indices = new ushort[length];
                for (int i = 0; i < length; i++)
                {
                    indices[i] = reader.ReadUInt16();
                    if (indices[i] >= vertices)
                        throw new InvalidDataException($"Invalid vertex index in geoset {meshes.Count}.");
                }
                Skip("GNDX", 1);
                Skip("MTGC", 4);
                Skip("MATS", 4);
                Require(12 + (index.Version > 800 ? 84 : 0) + 32);
                uint material = reader.ReadUInt32();
                source.Position += 8;
                int lod = index.Version > 800 ? reader.ReadInt32() : -1;
                source.Position += (index.Version > 800 ? 80 : 0) + 28;
                long extentBytes = reader.ReadUInt32() * 28L;
                Require(extentBytes);
                source.Position += extentBytes;
                bool Next(string tag)
                {
                    if (limit - source.Position < 4) return false;
                    string actual = Encoding.Latin1.GetString(reader.ReadBytes(4));
                    source.Position -= 4;
                    return actual == tag;
                }
                if (Next("TANG")) Skip("TANG", 16);
                if (Next("SKIN")) Skip("SKIN", 1);
                Vector2[] uv = [];
                if (Next("UVAS") && Count("UVAS", 8, 32) > 0)
                {
                    if (Count("UVBS", 8, vertices) != vertices)
                        throw new InvalidDataException("UV count differs from vertex count.");
                    uv = new Vector2[vertices];
                    for (int i = 0; i < vertices; i++)
                    {
                        uv[i] = new(reader.ReadSingle(), reader.ReadSingle());
                        if (!float.IsFinite(uv[i].X) || !float.IsFinite(uv[i].Y))
                            throw new InvalidDataException("Non-finite UV coordinate.");
                    }
                }
                meshes.Add(new(positions, indices, material, lod) { PositionOffset = positionOffset, UV = uv });
                source.Position = limit;
            }
        }
        return meshes.AsReadOnly();
    }
}
