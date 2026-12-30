using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>Inspect the stored UV0 coordinates, without wrapping or clipping to a texture tile.</summary>
public static class UVInspection
{
    private readonly record struct Triangle(Vector2 A, Vector2 B, Vector2 C);
    private readonly record struct Bounds(int Face, Vector2 Min, Vector2 Max);

    private static double Side(Vector2 a, Vector2 b, Vector2 p) =>
        ((double)b.X - a.X) * ((double)p.Y - a.Y) - ((double)b.Y - a.Y) * ((double)p.X - a.X);

    private static Triangle Read(Geoset mesh, int face)
    {
        int i = face * 3;
        var rows = mesh.Indices.Span;
        var uv = mesh.UV.Span;
        var a = uv[rows[i]];
        var b = uv[rows[i+1]];
        var c = uv[rows[i+2]];
        double sign = Side(a,b,c);
        return sign == 0 ? default : sign > 0 ? new(a,b,c) : new(a,c,b);
    }

    /// <summary>Pick one UV0 row. Repeated clicks cycle only through coincident corners.</summary>
    public static int PickCorner(Geoset mesh, Vector2 point, float radius, int after = -1)
    {
        if (!float.IsFinite(radius) || radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));
        var uv = mesh.UV.Span;
        int closest = -1;
        float best = radius*radius;
        for (int i=0;i<uv.Length;i++)
        {
            float d = Vector2.DistanceSquared(uv[i],point);
            if (d < best || (closest < 0 && d == best)) (closest,best) = (i,d);
        }
        if (closest < 0 || (uint)after >= uv.Length || uv[after] != uv[closest]) return closest;
        for (int i=after+1;i<uv.Length;i++) if (uv[i] == uv[closest]) return i;
        return closest;
    }

    /// <summary>Maximum divided by minimum directional texel density per face. Infinity means zero area.</summary>
    public static float[] StretchRatios(Geoset mesh, int width = 1, int height = 1)
    {
        if (mesh.UV.IsEmpty) throw new InvalidOperationException("No UV coordinates.");
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        var p = mesh.Positions.Span;
        var uv = mesh.UV.Span;
        var indices = mesh.Indices.Span;
        var result = new float[indices.Length/3];
        for (int f=0;f<result.Length;f++)
        {
            int a=indices[3*f], b=indices[3*f+1], c=indices[3*f+2];
            double x1=(double)p[b].X-p[a].X, y1=(double)p[b].Y-p[a].Y, z1=(double)p[b].Z-p[a].Z;
            double x2=(double)p[c].X-p[a].X, y2=(double)p[c].Y-p[a].Y, z2=(double)p[c].Z-p[a].Z;
            double u1=((double)uv[b].X-uv[a].X)*width, v1=((double)uv[b].Y-uv[a].Y)*height;
            double u2=((double)uv[c].X-uv[a].X)*width, v2=((double)uv[c].Y-uv[a].Y)*height;
            double nx=y1*z2-z1*y2, ny=z1*x2-x1*z2, nz=x1*y2-y1*x2;
            double areaProduct = Math.Sqrt(nx*nx+ny*ny+nz*nz)*Math.Abs(u1*v2-v1*u2);
            if (areaProduct == 0) { result[f] = float.PositiveInfinity; continue; }

            // The trace divided by twice the determinant magnitude gives (r+1/r)/2
            // for the two singular values' ratio r. A uniform rescale cancels out.
            double trace = (x1*x1+y1*y1+z1*z1)*(u2*u2+v2*v2) + (x2*x2+y2*y2+z2*z2)*(u1*u1+v1*v1)
                - 2*(x1*x2+y1*y2+z1*z2)*(u1*u2+v1*v2);
            double t = Math.Max(1,trace/(2*areaProduct));
            result[f]=(float)(t+Math.Sqrt((t-1)*(t+1)));
        }
        return result;
    }

    public static int[] CollapsedFaces(Geoset mesh)
    {
        if (mesh.UV.IsEmpty) throw new InvalidOperationException("No UV coordinates.");
        List<int> result = [];
        for (int i = 0; i < mesh.Indices.Length / 3; i++)
            if (Read(mesh,i) == default) result.Add(i);
        return result.ToArray();
    }

    // Both triangles are counterclockwise. A separating edge rejects even boundary-only contact.
    private static bool Intersects(Triangle x, Triangle y)
    {
        static bool Inside(Vector2 a, Vector2 b, Triangle other) =>
            Side(a,b,other.A) > 0 || Side(a,b,other.B) > 0 || Side(a,b,other.C) > 0;
        return Inside(x.A,x.B,y) && Inside(x.B,x.C,y) && Inside(x.C,x.A,y) &&
               Inside(y.A,y.B,x) && Inside(y.B,y.C,x) && Inside(y.C,y.A,x);
    }

    public static int[] OverlappingFaces(Geoset mesh)
    {
        if (mesh.UV.IsEmpty) throw new InvalidOperationException("No UV coordinates.");
        int faces = mesh.Indices.Length / 3;
        var sorted = new Bounds[faces];
        int n = 0;
        for (int i = 0; i < faces; i++)
        {
            var t = Read(mesh,i);
            if (t == default) continue;
            sorted[n++] = new(i, Vector2.Min(t.A, Vector2.Min(t.B,t.C)), Vector2.Max(t.A, Vector2.Max(t.B,t.C)));
        }
        Array.Sort(sorted, 0, n, Comparer<Bounds>.Create((a,b) => a.Min.X.CompareTo(b.Min.X)));
        var right = new float[n];
        for (int i = 0; i < n; i++)
            right[i] = i == 0 ? sorted[i].Max.X : Math.Max(right[i-1], sorted[i].Max.X);

        // Query in both directions so an already marked face can stop at its first hit.
        // Fail without changing the selection on pathological layouts.
        var marked = new bool[faces];
        int budget = 8_000_000;
        for (int i = 0; i < n; i++)
        {
            var a = sorted[i];
            if (marked[a.Face]) continue;
            var triangle = Read(mesh, a.Face);
            bool Hit(Bounds b)
            {
                if (--budget < 0) throw new InvalidOperationException("Too many candidate pairs for UV inspection.");
                if (b.Max.X <= a.Min.X || b.Max.Y <= a.Min.Y || b.Min.Y >= a.Max.Y ||
                    !Intersects(triangle, Read(mesh, b.Face))) return false;
                marked[a.Face] = marked[b.Face] = true;
                return true;
            }
            for (int j = i+1; j < n && sorted[j].Min.X < a.Max.X; j++)
                if (Hit(sorted[j])) break;
            if (marked[a.Face]) continue;
            for (int j = i-1; j >= 0 && right[j] > a.Min.X; j--)
                if (Hit(sorted[j])) break;
        }
        return Enumerable.Range(0, faces).Where(i => marked[i]).ToArray();
    }
}
