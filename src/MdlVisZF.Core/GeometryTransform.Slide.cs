using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    /// <summary>Prepare a contiguous indexed edge path for an interactive slide. No history until ApplyTransform.</summary>
    public GeometryTransform BeginEdgeSlide(int id, IEnumerable<MeshEdge> edges) =>
        GeometryTransform.Slide(id,Meshes[id],Offset(Meshes[id]),edges);
}

public sealed partial class GeometryTransform
{
    private sealed record SlideData(int[] Positive, int[]? Negative, int[] Faces);
    private SlideData? _slide;
    public bool IsEdgeSlide => _slide != null;
    public bool CanSlideBack => _slide?.Negative != null;

    internal static GeometryTransform Slide(int id, Geoset mesh, Vector3 offset, IEnumerable<MeshEdge> selection)
    {
        var edges = selection.ToHashSet();
        if (edges.Count == 0) throw new InvalidOperationException("Select an edge or a continuous loop.");
        var neighbors = new Dictionary<int,List<int>>();
        void Connect(int a,int b)
        {
            if (a == b || (uint)a >= mesh.Positions.Length) throw new InvalidOperationException("Invalid slide edge.");
            if (!neighbors.TryGetValue(a,out var row)) neighbors.Add(a,row=[]);
            if (row.Count == 2) throw new InvalidOperationException("A slide path cannot branch.");
            row.Add(b);
        }
        foreach (var e in edges) { Connect(e.A,e.B); Connect(e.B,e.A); }
        // Orient the path from the lowest endpoint, or the lowest row on a loop.
        int start = neighbors.Where(pair => pair.Value.Count == 1).Select(pair => pair.Key)
            .DefaultIfEmpty(neighbors.Keys.Min()).Min();
        var ordered = new List<int>(neighbors.Count);
        int previous = -1, current = start;
        do
        {
            ordered.Add(current);
            var pair = neighbors[current];
            if (pair.Count == 1 && previous >= 0) break;
            int next = previous < 0 ? pair.Min() : pair[0] == previous ? pair[1] : pair[0];
            previous = current;
            current = next;
        } while (current != start);
        if (ordered.Count != neighbors.Count) throw new InvalidOperationException("Slide a single connected path.");

        var graph = new MeshConnectivity(mesh);
        var diagonals = graph.Diagonals();
        var found = new Dictionary<MeshEdge,int>();
        var affected = new List<int>();
        for (int i=0;i<graph.Twin.Length;i++)
        {
            if (!neighbors.ContainsKey(graph.Row(i))) continue;
            if (graph.Twin[i] == MeshConnectivity.Ambiguous ||
                graph.Twin[MeshConnectivity.Prev(i)] == MeshConnectivity.Ambiguous)
                throw new InvalidOperationException("The path touches a non-manifold edge.");
            if (affected.Count == 0 || affected[^1] != i/3) affected.Add(i/3);
            var edge = graph.Edge(i);
            if (edges.Contains(edge)) found.TryAdd(edge,i);
        }
        if (edges.Count != found.Count) throw new InvalidOperationException("The path contains a missing edge.");

        // Each quad must supply the same destination for a shared endpoint.
        // Never join independent rows just because their positions coincide.
        int[]? Side(bool reverse)
        {
            var rails = new Dictionary<int,int>();
            bool Add(int from,int to)
            {
                if (neighbors.ContainsKey(to)) return false;
                return rails.TryAdd(from,to) || rails[from] == to;
            }
            for (int j=0;j<edges.Count;j++)
            {
                int a = ordered[j], b = ordered[(j+1)%ordered.Count];
                int edge = found[new MeshEdge(a,b)];
                if ((graph.Row(edge) != a) != reverse) edge = graph.Twin[edge];
                int bc = graph.NextSide(edge,diagonals);
                int cd = graph.NextSide(bc,diagonals);
                int da = graph.NextSide(cd,diagonals);
                if (da < 0 || !Add(graph.Row(edge),graph.Row(da)) || !Add(graph.Row(bc),graph.Row(cd)))
                    return null;
            }
            if (rails.Values.Distinct().Count() != ordered.Count) return null;
            return ordered.Select(row => rails[row]).ToArray();
        }
        var positive = Side(false);
        var negative = Side(true);
        if (positive == null) { positive = negative; negative = null; }
        if (positive == null) throw new InvalidOperationException("No continuous quad strip beside this path.");
        var edit = new GeometryTransform(id,mesh,offset,ordered,-1);
        edit._slide = new SlideData(positive,negative,affected.ToArray());
        return edit;
    }

    /// <summary>Slide in (-1, 1) along neighboring edges, or inward only at a border.</summary>
    public bool PreviewSlide(float fraction)
    {
        if (_slide == null) throw new InvalidOperationException("Start an edge slide first.");
        Valid = false;
        int[]? rails = fraction < 0 ? _slide.Negative : _slide.Positive;
        if (rails == null || !(Math.Abs(fraction) < 1)) return false;
        var source = Source.Positions.Span;
        for (int j=0;j<rails.Length;j++)
        {
            int row = _indices![j];
            var p = Vector3.Lerp(source[row],source[rails[j]],Math.Abs(fraction));
            var position = p + Offset;
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) return false;
            _preview[row] = p;
        }
        // Protect all adjacent triangles, including those outside the inferred strip.
        var indices = Source.Indices.Span;
        foreach (int face in _slide.Faces)
        {
            int a=indices[3*face], b=indices[3*face+1], c=indices[3*face+2];
            var normal=Vector3.Cross(source[b]-source[a],source[c]-source[a]);
            var changed=Vector3.Cross(_preview[b]-_preview[a],_preview[c]-_preview[a]);
            if (!(Vector3.Dot(normal,changed) > 0)) return false;
        }
        return Valid = true;
    }
}
