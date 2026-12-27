using System.Buffers.Binary;
using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>Original positions and binary layout stay immutable throughout an editing session.</summary>
public sealed class ModelDocument
{
    public const int MaxEditBytes = 64 * 1024 * 1024;
    private readonly byte[] _source;
    private readonly record struct Move(int Id, Vector3 Before, Vector3 After);
    private readonly Stack<Move> _undo = new();
    private readonly Stack<Move> _redo = new();
    private readonly Dictionary<Geoset, Vector3> _offsets = new(ReferenceEqualityComparer.Instance);
    public IReadOnlyList<Geoset> Meshes { get; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool HasEdits => _offsets.Count > 0;

    public ModelDocument(Stream stream)
    {
        if (stream.Length > MaxEditBytes) throw new InvalidDataException("Editing limit is 64 MiB.");
        stream.Position = 0;
        _source = new byte[checked((int)stream.Length)];
        stream.ReadExactly(_source);
        using var snapshot = new MemoryStream(_source, false);
        Meshes = MdxGeometry.Read(snapshot, MdxIndex.Read(snapshot));
    }

    public Vector3 Offset(Geoset mesh) => _offsets.GetValueOrDefault(mesh);

    private static bool Finite(Vector3 point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);

    public bool Translate(int id, Vector3 delta)
    {
        var mesh = Meshes[id];
        var before = Offset(mesh);
        var after = before + delta;
        if (!Finite(after)) throw new ArgumentOutOfRangeException(nameof(delta));
        if (after == before || mesh.Positions.IsEmpty) return false;
        foreach (var p in mesh.Positions.Span)
            if (!Finite(p + after)) throw new ArgumentOutOfRangeException(nameof(delta));
        _undo.Push(new(id, before, after));
        _redo.Clear();
        Set(id, after);
        return true;
    }

    private void Set(int id, Vector3 value)
    {
        if (value == Vector3.Zero) _offsets.Remove(Meshes[id]);
        else _offsets[Meshes[id]] = value;
    }

    public int? Undo()
    {
        if (!_undo.TryPop(out var move)) return null;
        Set(move.Id, move.Before);
        _redo.Push(move);
        return move.Id;
    }

    public int? Redo()
    {
        if (!_redo.TryPop(out var move)) return null;
        Set(move.Id, move.After);
        _undo.Push(move);
        return move.Id;
    }

    /// <summary>Patch VRTX coordinates only. Skeleton, animation, bounds and other blocks are untouched.</summary>
    public byte[] ExportGeometry()
    {
        byte[] copy = (byte[])_source.Clone();
        foreach (var (mesh, offset) in _offsets)
        {
            int start = checked((int)mesh.PositionOffset);
            foreach (var vertex in mesh.Positions.Span)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    if (offset[axis] != 0)
                        BinaryPrimitives.WriteSingleLittleEndian(copy.AsSpan(start), vertex[axis] + offset[axis]);
                    start += 4;
                }
            }
        }

        using var check = new MemoryStream(copy, false);
        var meshes = MdxGeometry.Read(check, MdxIndex.Read(check));
        if (meshes.Count != Meshes.Count) throw new InvalidDataException("Geoset count changed.");
        for (int i = 0; i < meshes.Count; i++)
        {
            var offset = Offset(Meshes[i]);
            var actual = meshes[i].Positions.Span;
            var original = Meshes[i].Positions.Span;
            if (actual.Length != original.Length) throw new InvalidDataException("Vertex count changed.");
            for (int j = 0; j < original.Length; j++)
                if (actual[j] != original[j] + offset)
                    throw new InvalidDataException($"Unexpected position in geoset {i}.");
        }
        return copy;
    }

    public void WriteNewFile(string path)
    {
        byte[] data = ExportGeometry();
        string destination = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, Path.GetRandomFileName());
        using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
        {
            try { file.Write(data); file.Flush(true); }
            catch { file.Dispose(); File.Delete(temporary); throw; }
        }
        try { File.Move(temporary, destination, overwrite: false); }
        finally { File.Delete(temporary); }
    }
}
