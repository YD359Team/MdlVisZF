namespace MdlVisZF.Core;

/// <summary>Selection operations on indexed components of one geoset. Inputs are never modified.</summary>
public static class MeshSelection
{
    public static HashSet<int> StepVertices(Geoset mesh, IReadOnlySet<int> selected, bool grow)
    {
        var result = selected.ToHashSet();
        var rows = mesh.Indices.Span;
        for (int i = 0; i < rows.Length; i++)
        {
            int a = rows[i], b = rows[MeshConnectivity.Next(i)];
            if (selected.Contains(a) == selected.Contains(b)) continue;
            if (grow) { result.Add(a); result.Add(b); }
            else { result.Remove(a); result.Remove(b); }
        }
        return result;
    }

    public static HashSet<MeshEdge> StepEdges(Geoset mesh, IReadOnlySet<MeshEdge> selected, bool grow)
    {
        var rows = mesh.Indices.Span;
        var touched = new bool[mesh.Positions.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            var edge = new MeshEdge(rows[i], rows[MeshConnectivity.Next(i)]);
            if (selected.Contains(edge) == grow) touched[edge.A] = touched[edge.B] = true;
        }
        var result = selected.ToHashSet();
        for (int i = 0; i < rows.Length; i++)
        {
            var edge = new MeshEdge(rows[i], rows[MeshConnectivity.Next(i)]);
            if (!touched[edge.A] && !touched[edge.B]) continue;
            if (grow) result.Add(edge);
            else result.Remove(edge);
        }
        return result;
    }

    public static HashSet<int> StepFaces(Geoset mesh, IReadOnlySet<int> selected, bool grow)
    {
        var graph = new MeshConnectivity(mesh);
        var result = selected.ToHashSet();
        for (int i = 0; i < graph.Twin.Length; i++)
        {
            int t = graph.Twin[i];
            if (t < 0 || selected.Contains(t/3) != grow) continue;
            if (grow) result.Add(i/3);
            else result.Remove(i/3);
        }
        return result;
    }

    /// <summary>Return a ring across opposite quad sides, or a loop through regular four-quad vertices.</summary>
    public static HashSet<MeshEdge> Trace(Geoset mesh, MeshEdge seed, bool ring)
    {
        var g = new MeshConnectivity(mesh);
        int start = -1;
        for (int i = 0; i < g.Twin.Length; i++)
            if (g.Edge(i) == seed) { start = i; break; }
        if (start < 0 || g.Twin[start] == MeshConnectivity.Ambiguous)
            throw new InvalidOperationException("Choose a manifold edge with consistent winding.");

        if (!ring && g.Twin[start] == MeshConnectivity.Boundary) return Border(g, start, mesh.Positions.Length);
        var diagonals = g.Diagonals();
        if (diagonals[start/3] == start) throw new InvalidOperationException("Select a side instead of a triangulation diagonal.");
        var result = new HashSet<MeshEdge> { seed };
        Walk(start);
        Walk(g.Twin[start]);
        return result;

        // Advance one side around a reconstructed quad, crossing its hidden diagonal if needed.
        int NextSide(int edge)
        {
            if (edge < 0 || diagonals[edge/3] < 0) return -1;
            int next = MeshConnectivity.Next(edge);
            return diagonals[edge/3] == next ? MeshConnectivity.Next(g.Twin[next]) : next;
        }

        int Around(int incoming)
        {
            int side = NextSide(incoming);
            return side < 0 ? -1 : g.Twin[side];
        }

        void Walk(int edge)
        {
            while (edge >= 0)
            {
                int next;
                if (ring) next = NextSide(NextSide(edge));
                else
                {
                    // Exactly four quads must meet here. Stop at poles and open fans.
                    int opposite = Around(Around(edge));
                    if (opposite < 0 || opposite == edge || Around(Around(opposite)) != edge) break;
                    next = opposite;
                }
                if (next < 0 || g.Twin[next] == MeshConnectivity.Ambiguous || !result.Add(g.Edge(next))) break;
                edge = g.Twin[next];
            }
        }
    }

    private static HashSet<MeshEdge> Border(MeshConnectivity g, int start, int count)
    {
        var outgoing = new int[count];
        var incoming = new int[count];
        var blocked = new bool[count];
        Array.Fill(outgoing, -1);
        Array.Fill(incoming, -1);
        for (int i = 0; i < g.Twin.Length; i++)
        {
            if (g.Twin[i] >= 0) continue;
            int a = g.Row(i), b = g.Row(MeshConnectivity.Next(i));
            if (g.Twin[i] == MeshConnectivity.Ambiguous) { blocked[a] = blocked[b] = true; continue; }
            if (outgoing[a] >= 0) blocked[a] = true;
            if (incoming[b] >= 0) blocked[b] = true;
            outgoing[a] = incoming[b] = i;
        }
        var result = new HashSet<MeshEdge> { g.Edge(start) };
        foreach (bool forward in new[] { true, false })
        {
            int edge = start;
            while (true)
            {
                int row = g.Row(forward ? MeshConnectivity.Next(edge) : edge);
                if (blocked[row]) break;
                edge = forward ? outgoing[row] : incoming[row];
                if (edge < 0 || !result.Add(g.Edge(edge))) break;
            }
        }
        return result;
    }
}
