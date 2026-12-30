using System.Numerics;

namespace MdlVisZF.Core;

// Preview positions are in geoset space. A document offset is applied only once,
// by the same viewport and export paths as for the original positions.
public sealed partial class GeometryTransform
{
    internal Geoset Source { get; }
    internal Vector3 Offset { get; }
    internal int Id { get; }
    private readonly int[]? _indices;
    private readonly Vector3[] _preview;
    private readonly int _mirror;
    private readonly List<(int Source,int Target)> _pairs = [];
    public ReadOnlyMemory<Vector3> Positions => _preview;
    public Vector3 Pivot { get; }
    public Vector3 Shift { get; private set; }
    public bool Valid { get; private set; }

    internal GeometryTransform(int id, Geoset source, Vector3 offset, IEnumerable<int>? selected, int mirror, Vector3? modelPivot = null)
    {
        (Id, Source, Offset) = (id, source, offset);
        _indices = selected?.Distinct().ToArray();
        _preview = source.Positions.ToArray();
        var center = Center(source, _indices);
        Pivot = modelPivot - offset ?? center;
        if (!float.IsFinite(Pivot.X) || !float.IsFinite(Pivot.Y) || !float.IsFinite(Pivot.Z))
            throw new InvalidOperationException("Pivot is outside the model coordinate range.");
        _mirror = mirror;
        if (mirror == -1 || _indices == null) return;
        if ((uint)mirror > 2) throw new ArgumentOutOfRangeException(nameof(mirror));
        // Pair positions once in model space. Explicit selection wins on both sides.
        var explicitRows = _indices.ToHashSet();
        var positions = new Dictionary<Vector3,int>();
        foreach (int i in _indices)
            positions.TryAdd(Reflect(_preview[i]),i);
        for (int i = 0; i < _preview.Length; i++)
            if (!explicitRows.Contains(i) && positions.TryGetValue(_preview[i],out int other))
                _pairs.Add((other,i));
    }

    private Vector3 Reflect(Vector3 local)
    {
        local[_mirror] = -local[_mirror]-2*Offset[_mirror];
        return local;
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
        if (IsEdgeSlide) throw new InvalidOperationException("Use PreviewSlide for this transform.");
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
        foreach (var (from,to) in _pairs)
        {
            var p = Reflect(_preview[from]);
            _preview[to] = p;
            if (!float.IsFinite(p[_mirror]+Offset[_mirror])) return false;
        }
        Valid = true;
        return true;
    }
}

public sealed partial class ModelDocument
{
    public GeometryTransform BeginTransform(int id, IEnumerable<int>? selected = null, int mirrorAxis = -1) =>
        new(id, Meshes[id], Offset(Meshes[id]), selected, mirrorAxis);

    /// <summary>Rotate and scale about a fixed model-space point. Position offsets are already included.</summary>
    public GeometryTransform BeginTransformAt(int id, Vector3 modelPivot, IEnumerable<int>? selected = null, int mirrorAxis = -1) =>
        new(id, Meshes[id], Offset(Meshes[id]), selected, mirrorAxis, modelPivot);

    public bool ApplyTransform(GeometryTransform edit)
    {
        if (!edit.Valid || !ReferenceEquals(Meshes[edit.Id], edit.Source) || Offset(edit.Source) != edit.Offset)
            throw new InvalidOperationException("Invalid or outdated transform.");
        if (edit.Source.Positions.Span.SequenceEqual(edit.Positions.Span)) return false;
        Commit(edit.Id, edit.Source with { Positions = edit.Positions.ToArray() }, edit.Offset);
        return true;
    }
}
