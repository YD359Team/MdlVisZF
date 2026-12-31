using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>MDX stores UVs per vertex. A shared row is indivisible until the artist splits it.</summary>
public static class MeshIslands
{
    // Do not weld by position or UV. Both may be identical on separate islands.
    private static int[] Components(int count, ReadOnlySpan<ushort> indices)
    {
        var parent = Enumerable.Range(0, count).ToArray();
        int Root(int row)
        {
            while (parent[row] != row)
            {
                parent[row] = parent[parent[row]];
                row = parent[row];
            }
            return row;
        }
        for (int i = 0; i < indices.Length; i += 3)
        {
            int root = Root(indices[i]);
            parent[Root(indices[i+1])] = root;
            parent[Root(indices[i+2])] = root;
        }
        for (int i = 0; i < count; i++) parent[i] = Root(i);
        return parent;
    }

    public static int[] LinkedVertices(Geoset mesh, IEnumerable<int> seeds)
    {
        var roots = Components(mesh.Positions.Length, mesh.Indices.Span);
        var selected = new bool[roots.Length];
        foreach (int i in seeds)
        {
            if ((uint)i >= roots.Length) throw new ArgumentOutOfRangeException(nameof(seeds));
            selected[roots[i]] = true;
        }
        return Enumerable.Range(0, roots.Length).Where(i => selected[roots[i]]).ToArray();
    }

    /// <summary>Pick an indexed island. Repeating a pick cycles through stacked UVs in face order.</summary>
    public static int[] PickUV(Geoset mesh, Vector2 point, IReadOnlySet<int>? selectedFaces = null)
    {
        var uv = mesh.UV.Span;
        if (uv.IsEmpty) return [];
        var indices = mesh.Indices.Span;
        var roots = Components(uv.Length, indices);
        var seen = new HashSet<int>();
        List<int> hits = [];
        int current = -1;
        static double Side(Vector2 a, Vector2 b, Vector2 p) =>
            ((double)b.X - a.X) * ((double)p.Y - a.Y) - ((double)b.Y - a.Y) * ((double)p.X - a.X);

        for (int i = 0; i < indices.Length; i += 3)
        {
            int root = roots[indices[i]];
            if (seen.Contains(root)) continue;
            var a = uv[indices[i]];
            var b = uv[indices[i+1]];
            var c = uv[indices[i+2]];
            double x = Side(a,b,point), y = Side(b,c,point), z = Side(c,a,point);
            if (Side(a,b,c) == 0 || !(x >= 0 && y >= 0 && z >= 0 || x <= 0 && y <= 0 && z <= 0)) continue;
            if (selectedFaces?.Contains(i/3) == true && current < 0) current = hits.Count;
            hits.Add(root);
            seen.Add(root);
        }
        if (hits.Count == 0) return [];
        int chosen = hits[(current+1) % hits.Count];
        List<int> faces = [];
        for (int i = 0; i < indices.Length; i += 3)
            if (roots[indices[i]] == chosen) faces.Add(i/3);
        return faces.ToArray();
    }

    private sealed class Chart
    {
        public Vector2 Min = new(float.MaxValue), Max = new(float.MinValue);
        public double X, Y;
        public double Width => (double)Max.X - Min.X;
        public double Height => (double)Max.Y - Min.Y;
    }

    // Pack rows of rectangles tallest first. One scale preserves relative texel density.
    // Only referenced rows are written. A projection may supply a subset of the triangles.
    internal static int Pack(Vector2[] uv, ReadOnlySpan<ushort> indices, double padding)
    {
        if (!double.IsFinite(padding) || padding is < 0 or >= .5)
            throw new ArgumentOutOfRangeException(nameof(padding));
        if (indices.IsEmpty) throw new InvalidOperationException("Select faces first.");
        var roots = Components(uv.Length, indices);
        var charts = new Chart?[roots.Length];
        foreach (int row in indices)
        {
            var chart = charts[roots[row]] ??= new();
            chart.Min = Vector2.Min(chart.Min, uv[row]);
            chart.Max = Vector2.Max(chart.Max, uv[row]);
        }
        var sorted = charts.OfType<Chart>().OrderByDescending(c => c.Height).ThenByDescending(c => c.Width).ToArray();
        if (sorted.Any(c => c.Width <= 0 || c.Height <= 0))
            throw new InvalidOperationException("Collapsed UV island. Unwrap it before packing.");

        bool Place(double scale)
        {
            double x = padding, y = padding, height = 0;
            foreach (var chart in sorted)
            {
                double w = chart.Width * scale, h = chart.Height * scale;
                if (w + 2 * padding > 1) return false;
                if (x + w + padding > 1)
                {
                    x = padding;
                    y += height + padding;
                    height = 0;
                }
                if (y + h + padding > 1) return false;
                chart.X = x;
                chart.Y = y;
                x += w + padding;
                height = Math.Max(height, h);
            }
            return true;
        }

        double low = 0, high = 1 / sorted.Max(c => Math.Max(c.Width, c.Height));
        for (int step = 0; step < 32; step++)
        {
            double mid = (low + high) / 2;
            if (Place(mid)) low = mid;
            else high = mid;
        }
        if (low == 0 || !Place(low)) throw new InvalidOperationException("Too many islands for this padding.");
        for (int i = 0; i < uv.Length; i++)
        {
            if (charts[roots[i]] is not { } chart) continue;
            uv[i] = new((float)(chart.X + ((double)uv[i].X - chart.Min.X) * low),
                        (float)(chart.Y + ((double)uv[i].Y - chart.Min.Y) * low));
        }
        return sorted.Length;
    }
}
