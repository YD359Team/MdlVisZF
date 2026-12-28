using System.Numerics;

namespace MdlVisZF.Core;

// Preview positions are in geoset space. A document offset is applied only once,
// by the same viewport and export paths as for the original positions.
public sealed class GeometryTransform
{
    internal Geoset Source { get; }
    internal Vector3 Offset { get; }
    internal int Id { get; }
    private readonly int[]? _indices;
    private readonly Vector3[] _preview;
    public ReadOnlyMemory<Vector3> Positions => _preview;
    public Vector3 Pivot { get; }
    public Vector3 Shift { get; private set; }
    public bool Valid { get; private set; }

    internal GeometryTransform(int id, Geoset source, Vector3 offset, IEnumerable<int>? selected)
    {
        (Id, Source, Offset) = (id, source, offset);
        _indices = selected?.Distinct().ToArray();
        _preview = source.Positions.ToArray();
        Pivot = Center(source, _indices);
    }

    public static Vector3 Center(Geoset mesh, IEnumerable<int>? selected)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (int i in selected ?? Enumerable.Range(0, mesh.Positions.Length))
        {
            var p = mesh.Positions.Span[i];
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        if (min.X > max.X) throw new InvalidOperationException("Select geometry first.");
        return min * .5f + max * .5f;
    }

    public bool Preview(Vector3 translation, Quaternion rotation, Vector3 scale)
    {
        Valid = false;
        Shift = translation;
        var source = Source.Positions.Span;
        bool linear = rotation != Quaternion.Identity || scale != Vector3.One;
        for (int j = 0; j < (_indices?.Length ?? source.Length); j++)
        {
            int i = _indices?[j] ?? j;
            var p = source[i];
            if (linear) p = Pivot + Vector3.Transform((p - Pivot) * scale, rotation);
            _preview[i] = p + translation;
            var result = _preview[i] + Offset;
            if (!float.IsFinite(result.X) || !float.IsFinite(result.Y) || !float.IsFinite(result.Z))
                return false;
        }
        Valid = true;
        return true;
    }
}

public sealed partial class ModelDocument
{
    public GeometryTransform BeginTransform(int id, IEnumerable<int>? selected = null) =>
        new(id, Meshes[id], Offset(Meshes[id]), selected);

    public bool ApplyTransform(GeometryTransform edit)
    {
        if (!edit.Valid || !ReferenceEquals(Meshes[edit.Id], edit.Source) || Offset(edit.Source) != edit.Offset)
            throw new InvalidOperationException("Invalid or outdated transform.");
        if (edit.Source.Positions.Span.SequenceEqual(edit.Positions.Span)) return false;
        Commit(edit.Id, edit.Source with { Positions = edit.Positions.ToArray() }, edit.Offset);
        return true;
    }
}
