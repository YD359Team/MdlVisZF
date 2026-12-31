using System.Numerics;

namespace MdlVisZF.Core;

public enum UVProjection { Planar, Box }

public sealed partial class ModelDocument
{
    /// <summary>Separate the selection without moving it or duplicating any faces.</summary>
    public int SplitFaces(int id, IEnumerable<int> faces) =>
        MapFaces(id, FaceSet(id, faces), null, 0).Added;

    /// <summary>Isolate and project selected faces into UV0 in a single undo step.</summary>
    public int UnwrapFaces(int id, IEnumerable<int> faces, UVProjection projection, double padding = .01) =>
        MapFaces(id, FaceSet(id, faces), projection, padding).Islands;

    public int PackIslands(int id, double padding = .01)
    {
        var mesh = Meshes[id];
        if (mesh.UV.IsEmpty) throw new InvalidOperationException("No UV coordinates.");
        var uv = mesh.UV.ToArray();
        int count = MeshIslands.Pack(uv, mesh.Indices.Span, padding);
        if (!mesh.UV.Span.SequenceEqual(uv)) Commit(id, mesh with { UV = uv }, Offset(mesh));
        return count;
    }

    private (int Added, int Islands) MapFaces(int id, HashSet<int> selected, UVProjection? projection, double padding)
    {
        var mesh = Meshes[id];
        if (projection != null && mesh.UV.IsEmpty) throw new InvalidOperationException("No UV coordinates.");
        if (projection is not (null or UVProjection.Planar or UVProjection.Box))
            throw new ArgumentOutOfRangeException(nameof(projection));
        int count = mesh.Positions.Length;
        var indices = mesh.Indices.ToArray();
        // Keep the original row on the unselected side, even if those faces occur last.
        var zones = new byte[count];
        for (int i = 0; i < indices.Length; i++)
            if (!selected.Contains(i / 3)) zones[indices[i]] = 1;

        Vector3 Normal(int face)
        {
            var p = mesh.Positions.Span;
            int k = face * 3;
            var a = p[indices[k]];
            var normal = Vector3.Cross(p[indices[k+1]] - a, p[indices[k+2]] - a);
            if (!Finite(normal) || normal == default) throw new InvalidOperationException("Cannot unwrap a degenerate face.");
            return normal;
        }

        Vector3 u = default, v = default;
        if (projection == UVProjection.Planar)
        {
            Vector3 sum = default;
            for (int f = 0; f < indices.Length / 3; f++)
                if (selected.Contains(f)) sum += Normal(f);
            var axis = Vector3.Normalize(sum);
            if (!Finite(axis) || selected.Any(f => !(Vector3.Dot(axis, Normal(f)) > 0)))
                throw new InvalidOperationException("Faces fold away from the plane. Select a smaller patch or use Box.");
            var up = Math.Abs(axis.Z) > .95f ? Vector3.UnitY : Vector3.UnitZ;
            u = Vector3.Normalize(Vector3.Cross(up, axis));
            v = Vector3.Cross(u, axis);
        }

        int limit = Math.Min(65536, 1_000_000 - Meshes.Sum(m => m.Positions.Length) + count);
        var copies = new Dictionary<(int Row, byte Zone), int>();
        var kept = Enumerable.Range(0, count).ToList();
        ushort[] mapped = projection == null ? [] : new ushort[selected.Count * 3];
        int next = 0;
        for (int f = 0; f < indices.Length / 3; f++)
        {
            if (!selected.Contains(f)) continue;
            byte zone = 2;
            if (projection == UVProjection.Box)
            {
                var normal = Normal(f);
                var abs = Vector3.Abs(normal);
                int axis = abs.X >= abs.Y && abs.X >= abs.Z ? 0 : abs.Y >= abs.Z ? 1 : 2;
                zone = (byte)(2 + axis * 2 + (normal[axis] < 0 ? 1 : 0));
            }
            for (int j = 0; j < 3; j++)
            {
                int k = 3*f + j, row = indices[k];
                if (zones[row] == 0) zones[row] = zone;
                if (zones[row] != zone)
                {
                    if (!copies.TryGetValue((row,zone), out int copy))
                    {
                        if (kept.Count >= limit) throw new InvalidOperationException("Vertex limit reached.");
                        copies.Add((row,zone), copy = kept.Count);
                        kept.Add(row);
                    }
                    indices[k] = (ushort)copy;
                }
                if (projection != null) mapped[next++] = indices[k];
            }
        }

        var source = kept.ToArray();
        var uv = mesh.UV.IsEmpty ? Array.Empty<Vector2>() : source.Select(i => mesh.UV.Span[i]).ToArray();
        int islands = 0;
        if (projection != null)
        {
            void Project(int row, byte zone)
            {
                var p = mesh.Positions.Span[source[row]];
                uv[row] = projection == UVProjection.Planar ? new(Vector3.Dot(p,u), Vector3.Dot(p,v)) :
                    zone switch
                    {
                        2 => new(p.Y,-p.Z), 3 => new(-p.Y,-p.Z),
                        4 => new(-p.X,-p.Z), 5 => new(p.X,-p.Z),
                        6 => new(p.X,-p.Y), _ => new(-p.X,-p.Y)
                    };
                if (!float.IsFinite(uv[row].X) || !float.IsFinite(uv[row].Y))
                    throw new InvalidOperationException("UV projection out of range.");
            }
            for (int row = 0; row < count; row++)
                if (zones[row] > 1) Project(row, zones[row]);
            foreach (var (key, copy) in copies) Project(copy, key.Zone);
            islands = MeshIslands.Pack(uv, mapped, padding);
        }

        if (copies.Count > 0)
        {
            StoreTopology(id, source.Select(i => mesh.Rows?[i] ?? i).ToArray(),
                source.Select(i => mesh.Positions.Span[i]).ToArray(), mesh.PrimitiveCounts,
                indices.ToList(), uv, source);
        }
        else if (!mesh.UV.Span.SequenceEqual(uv)) Commit(id, mesh with { UV = uv }, Offset(mesh));
        return (copies.Count, islands);
    }
}
