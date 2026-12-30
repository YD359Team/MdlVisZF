using System.Numerics;

namespace MdlVisZF.Core;

// A corner is also the directed edge from it to the next corner of its triangle.
// Use MDX indices throughout. Even exact position matches may be independent seams.
internal sealed class MeshConnectivity
{
    internal const int Boundary = -1, Ambiguous = -2;
    private readonly Geoset _mesh;
    internal int[] Twin { get; }
    internal static int Next(int i) => i % 3 == 2 ? i - 2 : i + 1;
    internal static int Prev(int i) => i % 3 == 0 ? i + 2 : i - 1;
    internal int Row(int i) => _mesh.Indices.Span[i];
    internal MeshEdge Edge(int i) => new(Row(i), Row(Next(i)));

    internal MeshConnectivity(Geoset mesh)
    {
        _mesh = mesh;
        int n = mesh.Indices.Length;
        Twin = new int[n];
        // At the three-million-index limit this uses 24 MB of temporary keys.
        // Avoid allocating a separate collection per edge.
        var keys = new ulong[n];
        for (int i = 0; i < n; i++)
        {
            var edge = Edge(i);
            keys[i] = ((ulong)edge.A << 48) | ((ulong)edge.B << 32) | (uint)i;
        }
        Array.Sort(keys);
        for (int i = 0; i < n;)
        {
            int end = i + 1;
            while (end < n && keys[i] >> 32 == keys[end] >> 32) end++;
            int a = (int)keys[i];
            if (end == i + 1 && Row(a) != Row(Next(a))) Twin[a] = Boundary;
            else if (end == i + 2 && a / 3 != (int)keys[i+1] / 3 && Row(a) != Row((int)keys[i+1]))
            {
                int b = (int)keys[i+1];
                Twin[a] = b;
                Twin[b] = a;
            }
            else
                for (int j = i; j < end; j++) Twin[(int)keys[j]] = Ambiguous;
            i = end;
        }
    }

    // Walk the sides of an inferred quad, skipping its triangulation diagonal.
    internal int NextSide(int edge, int[] diagonals)
    {
        if (edge < 0 || diagonals[edge/3] < 0 || diagonals[edge/3] == edge) return -1;
        int next = Next(edge);
        return diagonals[edge/3] == next ? Next(Twin[next]) : next;
    }

    // Infer only convex, consistently oriented pairs. Both triangles must agree
    // on a clearly longest side. Refuse folds and nearly equilateral ties.
    internal int[] Diagonals()
    {
        var p = _mesh.Positions.Span;
        var candidate = new int[Twin.Length / 3];
        Array.Fill(candidate, -1);
        for (int i = 0; i < Twin.Length; i += 3)
        {
            var a = p[Row(i)];
            var b = p[Row(i+1)];
            var c = p[Row(i+2)];
            float ab = Vector3.DistanceSquared(a,b), bc = Vector3.DistanceSquared(b,c), ca = Vector3.DistanceSquared(c,a);
            int k = ab > Math.Max(bc,ca) * 1.001f ? i :
                bc > Math.Max(ab,ca) * 1.001f ? i+1 : ca > Math.Max(ab,bc) * 1.001f ? i+2 : -1;
            if (k >= 0 && Twin[k] >= 0) candidate[i/3] = k;
        }

        for (int face = 0; face < candidate.Length; face++)
        {
            int k = candidate[face];
            if (k < 0) continue;
            int t = Twin[k];
            if (candidate[t/3] != t) { candidate[face] = -1; continue; }
            if (t < k) continue;
            var a = p[Row(k)];
            var b = p[Row(Next(k))];
            var c = p[Row(Prev(k))];
            var d = p[Row(Prev(t))];
            if (!Opposite(a,b,c,d) || !Opposite(c,d,a,b))
                candidate[face] = candidate[t/3] = -1;
        }
        return candidate;

        static bool Opposite(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var n = Vector3.Normalize(Vector3.Cross(b-a,c-a));
            var m = Vector3.Normalize(Vector3.Cross(d-a,b-a));
            return Vector3.Dot(n,m) >= .70710678f;
        }
    }
}
