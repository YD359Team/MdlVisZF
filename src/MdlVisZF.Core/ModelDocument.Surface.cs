using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    private int? _materialCount;

    public bool AssignMaterial(int id, uint material)
    {
        if (_materialCount == null)
        {
            using var input = new MemoryStream(_source, false);
            _materialCount = ModelAssets.Read(input, _index).MaterialCount;
        }
        if (material >= _materialCount.Value+_surfaces.Count) throw new ArgumentOutOfRangeException(nameof(material));
        var mesh = Meshes[id];
        if (mesh.MaterialId == material) return false;
        Commit(id, mesh with { MaterialId = material }, Offset(mesh));
        return true;
    }

    // UV0 only. Null selects the whole geoset. Empty vertex selections never expand to all.
    public bool TransformUV(int id, IEnumerable<int>? selection, Matrix3x2 transform)
    {
        var mesh = Meshes[id];
        if (mesh.UV.IsEmpty) throw new InvalidOperationException("No UV coordinates.");
        var uv = mesh.UV.ToArray();
        IEnumerable<int> targets = selection == null ? Enumerable.Range(0, uv.Length) : Selection(id, selection);
        bool changed = false;
        foreach (int i in targets)
        {
            var point = Vector2.Transform(uv[i], transform);
            if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
                throw new ArgumentOutOfRangeException(nameof(transform));
            changed |= point != uv[i];
            uv[i] = point;
        }
        if (changed) Commit(id, mesh with { UV = uv }, Offset(mesh));
        return changed;
    }
}
