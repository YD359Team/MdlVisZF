using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public sealed record Geoset(ReadOnlyMemory<Vector3> Positions, ReadOnlyMemory<ushort> Indices,
    uint MaterialId, int LevelOfDetail)
{
    public ReadOnlyMemory<Vector2> UV { get; init; }
    internal byte[] Groups { get; init; } = [];
    internal int[][] Matrices { get; init; } = [];
    internal bool CompleteGroups { get; init; } = true;
    internal bool EditedGroups { get; init; }
    internal bool EditedSkin { get; init; }
    public bool HasSkin => Skin.Length > 0;
    internal ushort[] Skin { get; init; } = [];

    public int? RigidBone { get; internal init; }

    public float Weight(int vertex, int bone)
    {
        if ((uint)vertex >= Positions.Length) throw new ArgumentOutOfRangeException(nameof(vertex));
        int total = 0, matched = 0;
        if (Skin.Length == Positions.Length * 8)
        {
            int p = vertex * 8;
            for (int i = 0; i < 4; i++)
            {
                total += Skin[p+4+i];
                if (Skin[p+i] == bone) matched += Skin[p+4+i];
            }
        }
        else if (vertex < Groups.Length && Groups[vertex] < Matrices.Length)
        {
            var ids = Matrices[Groups[vertex]];
            total = ids.Length;
            foreach (int id in ids) if (id == bone) matched++;
        }
        return total == 0 ? 0 : (float)matched / total;
    }

    public Vector3 Deform(int vertex, Vector3 p, IReadOnlyDictionary<int, Matrix4x4> pose) =>
        DeformCore(vertex, p, new Snapshot(pose));

    public Vector3 DeformSample(int vertex, Vector3 p, MdxMotion.Playback playback) =>
        DeformCore(vertex, p, new Sampled(playback));

    private interface ITransform
    {
        Vector3 Apply(int id, Vector3 p);
    }

    private readonly struct Snapshot(IReadOnlyDictionary<int, Matrix4x4> pose) : ITransform
    {
        public Vector3 Apply(int id, Vector3 p) => pose.TryGetValue(id, out var m) ? Vector3.Transform(p, m) : p;
    }

    private readonly struct Sampled(MdxMotion.Playback playback) : ITransform
    {
        public Vector3 Apply(int id, Vector3 p) => playback.Transform(id, p);
    }

    private Vector3 DeformCore<T>(int vertex, Vector3 p, T pose) where T : struct, ITransform
    {
        Vector3 sum = default;
        int total = 0;
        if (Skin.Length == Positions.Length * 8)
        {
            int offset = vertex * 8;
            for (int i = 0; i < 4; i++)
            {
                int weight = Skin[offset + 4 + i];
                if (weight == 0) continue;
                total += weight;
                sum += weight * pose.Apply(Skin[offset+i], p);
            }
        }
        else if (vertex < Groups.Length && Groups[vertex] < Matrices.Length)
        {
            foreach (int id in Matrices[Groups[vertex]])
            {
                total++;
                sum += pose.Apply(id, p);
            }
        }
        if (total == 0 || !float.IsFinite(sum.LengthSquared())) return p;
        return sum / total;
    }

    internal Vector3[]? GeneratedNormals { get; init; }
    internal int[]? Rows { get; init; }
    internal int[] PrimitiveCounts { get; init; } = [];
    internal int MaterialOffset { get; init; }
    internal int UVOffset { get; init; }
    internal int FaceOffset { get; init; }
    internal int AttributeOffset { get; init; }
    internal long PositionOffset { get; init; }
}

/// <summary>Reads triangles and their Classic or HD bone bindings.</summary>
public static class MdxGeometry
{
    public static IReadOnlyList<Geoset> Read(Stream source, MdxIndex index)
    {
        if (!index.SupportsMeshLayout)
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
                int faceOffset = checked((int)(source.Position - start));
                int[] counts = new int[groups];
                long expected = 0;
                for (int i = 0; i < groups; i++)
                {
                    uint count = reader.ReadUInt32();
                    if (count % 3 != 0) throw new InvalidDataException("Incomplete triangle.");
                    if (count > remainingIndices) throw new InvalidDataException("Too many triangle indices.");
                    counts[i] = (int)count;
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
                byte[] bindings = reader.ReadBytes(Count("GNDX", 1, vertices));
                int groupCount = Count("MTGC", 4, 65536);
                int[] lengths = new int[groupCount];
                for (int i = 0; i < groupCount; i++) lengths[i] = reader.ReadInt32();
                int remaining = Count("MATS", 4);
                var matrices = new int[Math.Min(groupCount, 256)][];
                for (int i = 0; i < matrices.Length; i++)
                {
                    int n = lengths[i];
                    if (n < 0 || n > remaining) throw new InvalidDataException("Invalid skin group.");
                    matrices[i] = new int[n <= 32 ? n : 0];
                    for (int j = 0; j < matrices[i].Length; j++) matrices[i][j] = reader.ReadInt32();
                    source.Position += (n - matrices[i].Length) * 4L;
                    remaining -= n;
                }
                source.Position += remaining * 4L;
                Require(12 + (index.Version > 800 ? 84 : 0) + 32);
                int materialOffset = checked((int)(source.Position - start));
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
                int attributeOffset = checked((int)(source.Position - start));
                if (Next("TANG")) Skip("TANG", 16);
                ushort[] skin = [];
                if (Next("SKIN"))
                {
                    bool wide = index.Version >= 1400;
                    int count = Count("SKIN", wide ? 2 : 1, vertices * 8);
                    skin = new ushort[count];
                    for (int i = 0; i < count; i++)
                        skin[i] = wide ? reader.ReadUInt16() : reader.ReadByte();
                }
                int uvOffset = 0;
                Vector2[] uv = [];
                if (Next("UVAS") && Count("UVAS", 8, 32) > 0)
                {
                    if (Count("UVBS", 8, vertices) != vertices)
                        throw new InvalidDataException("UV count differs from vertex count.");
                    uvOffset = checked((int)(source.Position - start));
                    uv = new Vector2[vertices];
                    for (int i = 0; i < vertices; i++)
                    {
                        uv[i] = new(reader.ReadSingle(), reader.ReadSingle());
                        if (!float.IsFinite(uv[i].X) || !float.IsFinite(uv[i].Y))
                            throw new InvalidDataException("Non-finite UV coordinate.");
                    }
                }
                meshes.Add(new(positions, indices, material, lod) { CompleteGroups = groupCount <= 256 && remaining == 0 && lengths.All(n => n <= 32), MaterialOffset = materialOffset, UVOffset = uvOffset, PositionOffset = positionOffset, PrimitiveCounts = counts, FaceOffset = faceOffset, AttributeOffset = attributeOffset, UV = uv, Groups = bindings, Matrices = matrices, Skin = skin });
                source.Position = limit;
            }
        }
        return meshes.AsReadOnly();
    }
}
