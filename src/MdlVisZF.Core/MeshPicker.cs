using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>Two-sided triangle picking in normalized document coordinates.</summary>
public static class MeshPicker
{
    public static float Nearest(ReadOnlySpan<Vector3> points, ReadOnlySpan<ushort> indices,
        Vector3 origin, Vector3 direction)
    {
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = points[indices[i]];
            var ab = points[indices[i + 1]] - a;
            var ac = points[indices[i + 2]] - a;
            var p = Vector3.Cross(direction, ac);
            float det = Vector3.Dot(ab, p);
            if (MathF.Abs(det) <= 1e-7f * ab.Length() * ac.Length()) continue;
            var offset = origin - a;
            float u = Vector3.Dot(offset, p) / det;
            if (u < 0 || u > 1) continue;
            var q = Vector3.Cross(offset, ab);
            float v = Vector3.Dot(direction, q) / det;
            if (v < 0 || u + v > 1) continue;
            float depth = Vector3.Dot(ac, q) / det;
            if (depth >= 0 && depth < nearest) nearest = depth;
        }
        return nearest;
    }
}
