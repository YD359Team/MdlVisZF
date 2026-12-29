using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>Original positions and binary layout stay immutable throughout an editing session.</summary>
public sealed partial class ModelDocument
{
    public const int MaxEditBytes = 64 * 1024 * 1024;
    private readonly byte[] _source;
    private readonly record struct State(Geoset Mesh, Vector3 Offset);
    private abstract record Entry(int Id, long Cost);
    private sealed record Change(int Id, State? Before, State After, long Cost, Geoset? Removed = null,SurfaceCopy? Surface=null) : Entry(Id, Cost);
    private readonly LinkedList<Entry> _undo = new();
    private readonly Stack<Entry> _redo = new();
    private readonly List<Geoset> _current;
    private readonly List<Geoset> _original;
    private readonly long[] _sourceOffsets;
    private readonly MdxIndex _index;
    private long _cost;
    public IReadOnlyList<Geoset> Original { get; }
    public IReadOnlyList<Geoset> Meshes { get; }
    public bool CanUndo => _undo.Count > 0;
    public bool LastHistoryWasKey { get; private set; }
    public bool CanRedo => _redo.Count > 0;
    private readonly Dictionary<Geoset, Vector3> _offsets = new(ReferenceEqualityComparer.Instance);
    public bool HasEdits => RibbonChanges || _surfaces.Count!=0 || ExpandOnExport || !_volumes.SequenceEqual(_initialVolumes) || AddedParticles>0 || _changedParticles.Count>0 || _bindEdits.Count != 0 || _sequences != null || _keys.Count != 0 || _rig.Count != 0 || _current.Count != _sourceOffsets.Length || _original.Any(m => m.PositionOffset == 0) || _offsets.Count > 0 || _current.Where((mesh,i) => !ReferenceEquals(mesh, Original[i])).Any();

    public ModelDocument(Stream stream)
    {
        if (stream.Length > MaxEditBytes) throw new InvalidDataException("Editing limit is 64 MiB.");
        stream.Position = 0;
        _source = new byte[checked((int)stream.Length)];
        stream.ReadExactly(_source);
        using var snapshot = new MemoryStream(_source, false);
        _index = MdxIndex.Read(snapshot);
        ReadParticles();
        ReadRibbons();
        ReadVolumes();
        _original = MdxGeometry.Read(snapshot, _index).ToList();
        _sourceOffsets = _original.Select(m => m.PositionOffset).ToArray();
        Original = _original.AsReadOnly();
        _current = [.. _original];
        Meshes = _current.AsReadOnly();
    }

    public Vector3 Offset(Geoset mesh) => _offsets.GetValueOrDefault(mesh);

    public Vector3 Position(int id, IEnumerable<int>? selected = null)
    {
        var mesh = Meshes[id];
        return GeometryTransform.Center(mesh, selected) + Offset(mesh);
    }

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
        Commit(id, mesh, after);
        return true;
    }

    private void Commit(int id, Geoset mesh, Vector3 offset)
    {
        var old = Meshes[id];
        long cost = ReferenceEquals(old, mesh) ? 128 :
            128 + (long)(old.Positions.Length + mesh.Positions.Length) * 48 +
            (old.Indices.Length + mesh.Indices.Length) * 2L + mesh.PrimitiveCounts.Length * 4L;
        Remember(new Change(id, new State(old, Offset(old)), new(mesh, offset), cost));
        Set(id, new(mesh, offset));
    }

    private void Remember(Entry change)
    {
        _undo.AddLast(change);
        _cost += change.Cost;
        while (_cost > MaxEditBytes && _undo.Count > 1)
        {
            _cost -= _undo.First!.Value.Cost;
            _undo.RemoveFirst();
        }
        _redo.Clear();
    }

    private void Set(int id, State value)
    {
        _offsets.Remove(_current[id]);
        _current[id] = value.Mesh;
        if (value.Offset != Vector3.Zero) _offsets[value.Mesh] = value.Offset;
    }

    public void DeleteMesh(int id)
    {
        var old = _current[id];
        var original = _original[id];
        if (original.PositionOffset != 0) ReferenceMap(id);
        var state = new State(old, Offset(old));
        RemoveMesh(id);
        Remember(new Change(id, state, state, 128L + old.Positions.Length * 64L + old.Indices.Length * 2L, original));
    }

    private void RemoveMesh(int id)
    {
        _offsets.Remove(_current[id]);
        _current.RemoveAt(id);
        _original.RemoveAt(id);
        if (_clipboard?.Id == id) _clipboard = null;
        else if (_clipboard?.Id > id) _clipboard = _clipboard with { Id = _clipboard.Id - 1 };
    }

    public int? Undo()
    {
        if (_undo.Last?.Value is not { } entry) return null;
        LastHistoryWasKey = entry is KeyChange or BatchChange { ClipsChanged: false };
        LastClipChange = null;
        if (entry is BoundsEdit or VolumeEdit)
        {
            if (entry is BoundsEdit bounds) ExpandOnExport=!bounds.Enabled;
            if (entry is VolumeEdit volume) RestoreVolume(volume.Index,volume.Before);
            _undo.RemoveLast(); _cost-=entry.Cost; _redo.Push(entry);
            return entry.Id;
        }
        if (entry is RibbonEdit ribbon)
        {
            RestoreRibbon(ribbon.Index,ribbon.Before);
            _undo.RemoveLast(); _cost-=entry.Cost; _redo.Push(entry);
            return entry.Id;
        }
        if (entry is ParticleEdit fx)
        {
            RestoreParticle(fx.Index,fx.Before);
            _undo.RemoveLast(); _cost -= fx.Cost; _redo.Push(fx);
            return fx.Id;
        }
        if (entry is BindEdit bind)
        {
            RestoreBind(bind.Index,bind.Before);
            _undo.RemoveLast(); _cost -= bind.Cost; _redo.Push(bind);
            return bind.Id;
        }
        if (entry is BatchChange batch)
        {
            RestoreBatch(batch.Before);
            if (batch.ClipsChanged) LastClipChange = batch.Before.Selected;
            _undo.RemoveLast(); _cost -= batch.Cost; _redo.Push(batch);
            return batch.Id;
        }
        if (entry is KeyChange key)
        {
            RestoreKeys(key.Bone, key.Before);
            _undo.RemoveLast(); _cost -= key.Cost; _redo.Push(key);
            return key.Id;
        }
        if (entry is RigChange rig)
        {
            RestoreRig(rig.Node, rig.Before);
            // A later creation can reuse this ID for an unrelated bone.
            if (rig.Before == null && _clipboard is { } clip && !Motion.Nodes.Any(n => n.Id == rig.Node)
                && clip.Selected.Any(i => clip.Mesh.Weight(i, rig.Node) > 0))
                _clipboard = null;
            _undo.RemoveLast();
            _cost -= rig.Cost;
            _redo.Push(rig);
            return rig.Id;
        }
        var change = (Change)entry;
        _undo.RemoveLast();
        _cost -= change.Cost;
        if (change.Removed != null)
        {
            _original.Insert(change.Id, change.Removed);
            _current.Insert(change.Id, change.Removed);
            if (_clipboard?.Id >= change.Id) _clipboard = _clipboard with { Id = _clipboard.Id + 1 };
        }
        if (change.Before is State before) Set(change.Id, before);
        else RemoveMesh(change.Id);
        if (change.Surface!=null) _surfaces.RemoveAt(_surfaces.Count-1);
        _redo.Push(change);
        return change.Id;
    }

    public int? Redo()
    {
        if (!_redo.TryPop(out var entry)) return null;
        LastHistoryWasKey = entry is KeyChange or BatchChange { ClipsChanged: false };
        LastClipChange = null;
        if (entry is BoundsEdit or VolumeEdit)
        {
            if (entry is BoundsEdit bounds) ExpandOnExport=bounds.Enabled;
            if (entry is VolumeEdit volume) RestoreVolume(volume.Index,volume.After);
            _undo.AddLast(entry); _cost+=entry.Cost;
            return entry.Id;
        }
        if (entry is RibbonEdit ribbon)
        {
            RestoreRibbon(ribbon.Index,ribbon.After);
            _undo.AddLast(entry); _cost+=entry.Cost;
            return entry.Id;
        }
        if (entry is ParticleEdit fx)
        {
            RestoreParticle(fx.Index,fx.After);
            _undo.AddLast(fx); _cost += fx.Cost;
            return fx.Id;
        }
        if (entry is BindEdit bind)
        {
            RestoreBind(bind.Index,bind.After);
            _undo.AddLast(bind); _cost += bind.Cost;
            return bind.Id;
        }
        if (entry is BatchChange batch)
        {
            RestoreBatch(batch.After);
            if (batch.ClipsChanged) LastClipChange = batch.After.Selected;
            _undo.AddLast(batch); _cost += batch.Cost;
            return batch.Id;
        }
        if (entry is KeyChange key)
        {
            RestoreKeys(key.Bone, key.After);
            _undo.AddLast(key); _cost += key.Cost;
            return key.Id;
        }
        if (entry is RigChange rig)
        {
            RestoreRig(rig.Node, rig.After);
            _undo.AddLast(rig);
            _cost += rig.Cost;
            return rig.Id;
        }
        var change = (Change)entry;
        if (change.Removed != null) RemoveMesh(change.Id);
        else if (change.Before == null)
        {
            _original.Add(change.After.Mesh);
            _current.Add(change.After.Mesh);
        }
        else Set(change.Id, change.After);
        if (change.Surface!=null) _surfaces.Add(change.Surface);
        _undo.AddLast(change);
        _cost += change.Cost;
        return change.Id;
    }

    public byte[] ExportGeometry()
    {
        byte[] copy = WriteVolumes(Rebuild());
        using var check = new MemoryStream(copy, false);
        var index = MdxIndex.Read(check);
        if ((_keys.Count != 0 || _rig.Count != 0) && !MdxMotion.Read(check, index).Nodes.SequenceEqual(Motion.Nodes))
            throw new InvalidDataException("Skeleton verification failed.");
        if (_sequences != null && !MdxMotion.Read(check, index).Clips.SequenceEqual(Motion.Clips))
            throw new InvalidDataException("Animation verification failed.");
        var meshes = MdxGeometry.Read(check, index);
        if (meshes.Count != Meshes.Count) throw new InvalidDataException("Geoset count changed.");
        for (int i = 0; i < meshes.Count; i++)
        {
            var offset = Offset(Meshes[i]);
            if (meshes[i].MaterialId != Meshes[i].MaterialId || !meshes[i].UV.Span.SequenceEqual(Meshes[i].UV.Span))
                throw new InvalidDataException($"Material or UV mismatch in geoset {i}.");
            var actual = meshes[i].Positions.Span;
            var original = Meshes[i].Positions.Span;
            if (!meshes[i].Indices.Span.SequenceEqual(Meshes[i].Indices.Span)) throw new InvalidDataException("Face mismatch.");
            if (actual.Length != original.Length) throw new InvalidDataException("Vertex count changed.");
            for (int j = 0; j < original.Length; j++)
                if (actual[j] != original[j] + offset)
                    throw new InvalidDataException($"Unexpected position in geoset {i}.");
        }
        if (ExpandOnExport) ScanBounds(copy,index,meshes,true);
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
