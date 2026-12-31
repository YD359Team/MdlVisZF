namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    /// <summary>Make a permanent indexed seam and return both sides. UV coordinates stay in place.</summary>
    public HashSet<MeshEdge> CutSeam(int id, IEnumerable<MeshEdge> selection)
    {
        var mesh = Meshes[id];
        var requested = selection.ToHashSet();
        if (requested.Count == 0) throw new InvalidOperationException("Select a seam path first.");
        var graph = new MeshConnectivity(mesh);
        var affected = new bool[mesh.Positions.Length];
        var cuts = new List<int>();
        int found = 0;
        for (int i = 0; i < graph.Twin.Length; i++)
        {
            int twin = graph.Twin[i];
            if (twin >= 0 && twin < i) continue;
            var edge = graph.Edge(i);
            if (!requested.Contains(edge)) continue;
            if (twin == MeshConnectivity.Ambiguous) throw new InvalidOperationException("Ambiguous seam edge.");
            found++;
            if (twin == MeshConnectivity.Boundary) continue;
            cuts.Add(i);
            affected[edge.A] = affected[edge.B] = true;
        }
        if (found != requested.Count) throw new InvalidOperationException("Selection contains a missing edge.");
        if (cuts.Count == 0) throw new InvalidOperationException("These edges are already separate.");

        // Each fan of corners joined across uncut edges keeps one vertex record.
        // An open cut may end at an interior vertex without splitting the tip.
        var parent = Enumerable.Range(0, graph.Twin.Length).ToArray();
        int Root(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }
        for (int i = 0; i < graph.Twin.Length; i++)
        {
            if (!affected[graph.Row(i)]) continue;
            int twin = graph.Twin[i];
            if (twin == MeshConnectivity.Ambiguous || graph.Twin[MeshConnectivity.Prev(i)] == MeshConnectivity.Ambiguous)
                throw new InvalidOperationException("The path touches an invalid or non-manifold edge.");
            if (twin >= 0 && !requested.Contains(graph.Edge(i)))
                parent[Root(i)] = Root(MeshConnectivity.Next(twin));
        }

        int count = mesh.Positions.Length;
        int limit = Math.Min(65536, 1_000_000 - Meshes.Sum(m => m.Positions.Length) + count);
        var kept = Enumerable.Range(0, count).ToList();
        var assigned = new bool[count];
        var fan = new Dictionary<int, int>();
        var indices = mesh.Indices.ToArray();
        for (int i = 0; i < indices.Length; i++)
        {
            int row = indices[i];
            if (!affected[row]) continue;
            int root = Root(i);
            if (!fan.TryGetValue(root, out int mapped))
            {
                mapped = row;
                if (assigned[row])
                {
                    if (kept.Count >= limit) throw new InvalidOperationException("Vertex limit reached.");
                    mapped = kept.Count;
                    kept.Add(row);
                }
                assigned[row] = true;
                fan.Add(root, mapped);
            }
            indices[i] = checked((ushort)mapped);
        }

        MeshEdge Remapped(int i) => new(indices[i], indices[MeshConnectivity.Next(i)]);
        var sides = new HashSet<MeshEdge>();
        foreach (int i in cuts)
        {
            var a = Remapped(i);
            var b = Remapped(graph.Twin[i]);
            if (a == b) throw new InvalidOperationException("Extend the seam to a boundary or close the loop.");
            sides.Add(a);
            sides.Add(b);
        }

        StoreTopology(id, kept.Select(i => mesh.Rows?[i] ?? i).ToArray(),
            kept.Select(i => mesh.Positions.Span[i]).ToArray(), mesh.PrimitiveCounts, indices.ToList(),
            mesh.UV.IsEmpty ? [] : kept.Select(i => mesh.UV.Span[i]).ToArray(), kept.ToArray());
        return sides;
    }
}
