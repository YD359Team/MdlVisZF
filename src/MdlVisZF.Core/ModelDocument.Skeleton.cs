using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Negative history IDs identify rig edits. Mesh indices are always non-negative.
    private sealed record RigChange(int Node, RigNode? Before, RigNode After) : Entry(~Node, 512);
    private readonly Dictionary<int, RigNode> _rig = [];
    private MdxMotion? _motion;

    public MdxMotion Motion
    {
        get
        {
            if (_motion != null) return _motion;
            using var stream = new MemoryStream(RewriteRig(_source, true), false);
            return _motion = MdxMotion.Read(stream, MdxIndex.Read(stream));
        }
    }

    private void RestoreRig(int id, RigNode? node)
    {
        if (node == null) _rig.Remove(id);
        else _rig[id] = node;
        _motion = null;
        _bones = null;
    }

    private void CommitRig(RigNode node)
    {
        var old = _rig.GetValueOrDefault(node.Id);
        var previous = Motion;
        RestoreRig(node.Id, node);
        try
        {
            // Validate parent chains, binary layout and combined geometry size before recording.
            if (Motion.Nodes.FirstOrDefault(n => n.Id == node.Id) != node)
                throw new InvalidDataException("Cannot represent this bone in the source model.");
            Rebuild();
        }
        catch
        {
            RestoreRig(node.Id, old);
            _motion = previous;
            throw;
        }
        Remember(new RigChange(node.Id, old, node));
    }

    private void ValidateJoint(int id, string name, int parent, Vector3 pivot)
    {
        if (!Finite(pivot)) throw new InvalidOperationException("Enter finite pivot coordinates.");
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl) || Encoding.UTF8.GetByteCount(name) > 79)
            throw new InvalidOperationException("Use a bone name of 1–79 UTF-8 bytes.");
        if (Motion.Nodes.Any(n => n.Id != id && n.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("This joint name already exists.");
        if (parent != -1 && !Motion.Nodes.Any(n => n.Id == parent))
            throw new InvalidOperationException("Choose a parent in this skeleton.");
        var parents = Motion.Nodes.ToDictionary(n => n.Id, n => n.Parent);
        for (int p = parent; p != -1; p = parents.GetValueOrDefault(p, -1))
            if (p == id) throw new InvalidOperationException("A bone cannot be parented to itself or its descendants.");
    }

    public int AddBone(string name, Vector3 pivot, int parent = -1)
    {
        if (_index.Chunks.Any(c => c.Tag == "BPOS" && c.Size != 0))
            throw new InvalidOperationException("Adding bones requires updating this model’s bind pose (BPOS).");
        long count = _index.Chunks.Where(c => c.Tag == "PIVT").Sum(c => (long)c.Size) / 12;
        long next = Math.Max(count, NextNodeId);
        if (next >= 65536 || Motion.Nodes.Count >= 8192) throw new InvalidOperationException("Skeleton limit reached.");
        int id = (int)next;
        ValidateJoint(id, name, parent, pivot);
        CommitRig(new RigNode(name, id, parent, pivot, false));
        return id;
    }

    public bool EditBone(int id, string name, int parent, Vector3 pivot)
    {
        var old = Motion.Nodes.FirstOrDefault(n => n.Id == id && !n.Helper)
            ?? throw new InvalidOperationException("Choose an existing bone.");
        var node = old with { Name = name, Parent = parent, Pivot = pivot };
        if (node == old) return false;
        if (id >= 65536) throw new InvalidOperationException("Pivot index exceeds the editing limit.");
        ValidateJoint(id, name, parent, pivot);
        CommitRig(node);
        return true;
    }

    private byte[] RewriteRig(byte[] input, bool motionOnly = false)
    {
        if (_sequences != null) input = RewriteSequences(input, motionOnly);
        if (_rig.Count == 0 && _keys.Count == 0 && AddedParticles == 0 && AddedRibbons==0 && !AddedVolume) return input;
        using var stream = new MemoryStream(input, false);
        var chunks = MdxIndex.Read(stream).Chunks;
        var pending = new Dictionary<int,RigNode>(_rig);
        int Int(int p) => BinaryPrimitives.ReadInt32LittleEndian(input.AsSpan(p));
        int pivotCount = checked((int)chunks.Where(c => c.Tag == "PIVT").Sum(c => (long)c.Size) / 12);
        int extra = Math.Max(0, _rig.Keys.DefaultIfEmpty(-1).Max() + 1 - pivotCount);
        var added = _particles.Skip(_originalParticles.Count).ToDictionary(n=>n.Id,n=>n.Pivot);
        foreach (var r in _ribbons.Skip(_initialRibbons.Count)) added.Add(r.Id,r.Pivot);
        if (AddedVolume) added.Add(_volumes[^1].Id, _volumes[^1].Box.Center);
        if (added.Count>0) extra = Math.Max(extra,added.Keys.Max()+1-pivotCount);
        var bones = chunks.Where(c => c.Tag == "BONE").ToArray();
        var pivots = chunks.Where(c => c.Tag == "PIVT").ToArray();
        using var output = new MemoryStream(input.Length);
        using var writer = new BinaryWriter(output);
        writer.Write("MDLX"u8);
        void Name(string name)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(name);
            writer.Write(bytes);
            writer.Write(new byte[80-bytes.Length]);
        }
        void Point(Vector3 p) { writer.Write(p.X); writer.Write(p.Y); writer.Write(p.Z); }
        int pivot = 0;
        foreach (var c in chunks)
        {
            int p = (int)c.DataOffset, end = p + (int)c.Size;
            if (c.Tag is not ("BONE" or "PIVT" or "HELP")) { writer.Write(input, p-8, end-p+8); continue; }
            writer.Write(input,p-8,8);
            long start = output.Position;
            if (c.Tag is "BONE" or "HELP")
            {
                int tail = c.Tag == "BONE" ? 8 : 0;
                while (p < end)
                {
                    if (end-p < 96+tail || Int(p) < 96 || Int(p) > end-p-tail) throw new InvalidDataException("Invalid BONE.");
                    int size = Int(p)+tail;
                    int id = Int(p+84);
                    var tracks = _keys.GetValueOrDefault(id);
                    writer.Write(tracks == null ? size-tail : 96+tracks.Length);
                    if (pending.Remove(id, out var node))
                    {
                        string oldName = Encoding.UTF8.GetString(input,p+4,80).Split('\0')[0];
                        if (oldName == node.Name) writer.Write(input,p+4,80); else Name(node.Name);
                        writer.Write(node.Id); writer.Write(node.Parent);
                    }
                    else writer.Write(input,p+4,88);
                    writer.Write(input,p+92,4);
                    if (tracks == null) writer.Write(input,p+96,size-96-tail);
                    else writer.Write(tracks);
                    writer.Write(input,p+size-tail,tail);
                    p += size;
                }
                if (tail != 0 && c == bones[^1]) AppendBones();
            }
            else
            {
                for (; p < end; p += 12, pivot++)
                    if (_rig.TryGetValue(pivot, out var node)) Point(node.Pivot);
                    else writer.Write(input,p,12);
                if (c == pivots[^1]) AppendPivots();
            }
            BinaryPrimitives.WriteInt32LittleEndian(output.GetBuffer().AsSpan((int)start-4), (int)(output.Position-start));
        }
        if (bones.Length == 0 && pending.Count != 0) { writer.Write("BONE"u8); writer.Write(pending.Count*104 + pending.Keys.Sum(id => _keys.GetValueOrDefault(id)?.Length ?? 0)); AppendBones(); }
        if (pivots.Length == 0 && extra > 0) { writer.Write("PIVT"u8); writer.Write(extra*12); AppendPivots(); }
        if (output.Length > MaxEditBytes) throw new InvalidDataException("Skeleton exceeds editing limit.");
        return output.ToArray();

        void AppendBones()
        {
            foreach (var node in pending.Values.OrderBy(n => n.Id))
            {
                byte[] tracks = _keys.GetValueOrDefault(node.Id) ?? [];
                writer.Write(96 + tracks.Length); Name(node.Name); writer.Write(node.Id); writer.Write(node.Parent);
                writer.Write(256); writer.Write(tracks); writer.Write(-1); writer.Write(-1);
            }
        }
        void AppendPivots()
        {
            for (int i = pivotCount; i < pivotCount + extra; i++) Point(_rig.GetValueOrDefault(i)?.Pivot ?? added.GetValueOrDefault(i));
        }
    }
}
