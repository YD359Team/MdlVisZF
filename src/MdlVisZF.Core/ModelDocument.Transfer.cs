using System.Buffers.Binary;
using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Detached rest geometry. No source document, file handles or foreign node IDs.
    public sealed class MeshCopy
    {
        internal Geoset Data { get; }
        internal SurfaceCopy? Surface { get; init; }
        public IReadOnlyList<int> TextureIds => Surface==null ? [] : Array.AsReadOnly(Surface.Ids);
        public string? BoneName { get; }
        internal MeshCopy(Geoset data, string? boneName) => (Data, BoneName) = (data, boneName);
        public int VertexCount => Data.Positions.Length;
    }

    public MeshCopy CopyMesh(int id, IEnumerable<int>? selection = null, ISet<int>? faces = null)
        => CopyRest(id,selection,faces,true);

    private MeshCopy CopyRest(int id,IEnumerable<int>? selection,ISet<int>? faces,bool includeSurface)
    {
        var mesh = Meshes[id];
        int n = mesh.Positions.Length;
        int[] keys = selection == null ? Enumerable.Range(0,n).ToArray() : Selection(id, selection);
        if (keys.Length == 0) throw new InvalidOperationException("Nothing to copy.");
        if (keys.Length > 65536) throw new InvalidOperationException("Select at most 65,536 vertices.");
        var map = new int[n];
        Array.Fill(map, -1);
        var points = new Vector3[keys.Length];
        var normals = new Vector3[keys.Length];
        var uv = new Vector2[keys.Length];
        var offset = Offset(mesh);
        var source = Original[id];
        int nrms = checked((int)source.PositionOffset + source.Positions.Length * 12);
        bool readNormals = source.PositionOffset != 0 &&
            BinaryPrimitives.ReadInt32LittleEndian(_source.AsSpan(nrms+4)) == source.Positions.Length;
        float Read(int p) => BinaryPrimitives.ReadSingleLittleEndian(_source.AsSpan(p));
        for (int i = 0; i < keys.Length; i++)
        {
            int v = keys[i], row = mesh.Rows?[v] ?? v;
            map[v] = i;
            points[i] = mesh.Positions.Span[v] + offset;
            if (!mesh.UV.IsEmpty) uv[i] = mesh.UV.Span[v];
            if (readNormals)
            {
                int p = nrms + 8 + row*12;
                normals[i] = new(Read(p), Read(p+4), Read(p+8));
            }
            else if (mesh.GeneratedNormals != null) normals[i] = mesh.GeneratedNormals[row];
            if (!Finite(normals[i]) || normals[i] == default) normals[i] = Vector3.UnitZ;
        }

        List<ushort> indices = [];
        var t = mesh.Indices.Span;
        for (int i = 0; i < t.Length; i += 3)
        {
            if (faces != null && !faces.Contains(i/3)) continue;
            int a = map[t[i]], b = map[t[i+1]], c = map[t[i+2]];
            if (a < 0 || b < 0 || c < 0) continue;
            indices.Add((ushort)a);
            indices.Add((ushort)b);
            indices.Add((ushort)c);
        }
        string? name;
        try { name = includeSurface ? RigidName(mesh, keys) : null; }
        catch (InvalidDataException) { name = null; } // Motion may be unavailable on an otherwise editable file.
        return new MeshCopy(new Geoset(points, indices.ToArray(), 0, -1)
        {
            GeneratedNormals = normals, UV = uv, Groups = new byte[keys.Length],
            Matrices = [[0]], PrimitiveCounts = [indices.Count]
        }, name) { Surface=includeSurface ? StaticSurface(mesh.MaterialId) : null };
    }

    public int PasteMesh(MeshCopy copy, uint material = 0)
    {
        var mesh = copy.Data with { MaterialId = material };
        RigNode? match;
        try { match = UniqueBone(copy.BoneName); }
        catch (InvalidDataException) { match = null; }
        return AppendGeometry(match == null ? mesh : Rigid(mesh, match.Id));
    }
}
