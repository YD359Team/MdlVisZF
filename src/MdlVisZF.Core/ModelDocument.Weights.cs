namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Classic groups give every member equal weight. SKIN has four explicit influences.
    public void BindVertices(int id, IEnumerable<int> selected, int bone, int percent = 100)
    {
        if (!Bones().Any(n => n.Id == bone)) throw new InvalidOperationException("Choose a bone from this model.");
        ApplyWeights(id,Selection(id,selected),_ => bone,percent,null);
    }

    public void PaintSkin(int id, IReadOnlyDictionary<int,float> strengths, int bone, int percent)
    {
        if (!Meshes[id].HasSkin || !Bones().Any(n => n.Id == bone))
            throw new InvalidOperationException("Soft painting requires SKIN and an existing bone.");
        if (strengths.Values.Any(s => !float.IsFinite(s) || s < 0 || s > 1))
            throw new InvalidOperationException("Invalid brush strength.");
        ApplyWeights(id,Selection(id,strengths.Keys),_ => bone,percent,strengths);
    }

    private void ApplyWeights(int id, int[] keys, Func<int,int> targetBone, int percent,
        IReadOnlyDictionary<int,float>? strengths)
    {
        var mesh = Meshes[id];
        var changed = mesh with { RigidBone = null, Rows = SourceRows(mesh) };
        if (mesh.Skin.Length != 0)
        {
            if (mesh.Skin.Length != mesh.Positions.Length * 8) throw new InvalidDataException("Incomplete SKIN.");
            if (percent is < 0 or > 100) throw new InvalidOperationException("Use a weight from 0 to 100.");
            var skin = mesh.Skin.ToArray();
            foreach (int i in keys)
            {
                int bone = targetBone(i);
                if (bone > (_index.Version >= 1400 ? ushort.MaxValue : byte.MaxValue))
                    throw new InvalidOperationException("Bone ID exceeds this SKIN format.");
                int target = (255*percent + 50)/100;
                if (strengths != null)
                {
                    int old = (int)MathF.Round(mesh.Weight(i,bone)*255);
                    target = (int)MathF.Round(old+(target-old)*strengths[i]);
                    if (target == old) continue;
                }
                SetInfluence(skin.AsSpan(i*8,8),(ushort)bone,target);
            }
            if (skin.AsSpan().SequenceEqual(mesh.Skin)) return;
            changed = changed with { Skin = skin, EditedSkin = true };
        }
        else
        {
            if (percent is not (50 or 100)) throw new InvalidOperationException("Classic supports full or equal binding here.");
            if (!mesh.CompleteGroups || mesh.Groups.Length != mesh.Positions.Length)
                throw new InvalidOperationException("Unsupported matrix groups.");
            var groups = mesh.Groups.ToArray();
            var table = mesh.Matrices.ToList();
            var remap = new Dictionary<(byte,int),byte>();
            foreach (int i in keys)
            {
                int bone = targetBone(i);
                byte old = groups[i];
                if (!remap.TryGetValue((old,bone), out byte group))
                {
                    int[] ids = [bone];
                    if (percent == 50)
                    {
                        if (old >= mesh.Matrices.Length)
                            throw new InvalidOperationException("Use 100% to replace a broken matrix group.");
                        var other = mesh.Matrices[old].Where(v => v != bone).Distinct().ToArray();
                        if (other.Length != 1) throw new InvalidOperationException("Equal blend requires one other bone on each vertex.");
                        ids = [other[0], bone];
                    }
                    remap[(old,bone)] = group = GroupIndex(table, ids);
                }
                groups[i] = group;
            }
            if (table.Count == mesh.Matrices.Length)
            {
                if (groups.AsSpan().SequenceEqual(mesh.Groups)) return;
            }
            else
            {
                // Appending a group must not silently bind an invalid index outside the selection.
                var repaired = new HashSet<int>(keys);
                for (int i = 0; i < groups.Length; i++)
                    if (groups[i] >= mesh.Matrices.Length && groups[i] < table.Count && !repaired.Contains(i))
                        throw new InvalidOperationException("Select the other vertices referencing this missing group first.");
            }
            changed = changed with { Groups = groups, Matrices = table.ToArray(), EditedGroups = true };
        }
        Rebuild(id, changed);
        Commit(id, changed, Offset(mesh));
    }

    private static byte GroupIndex(List<int[]> table, int[] ids)
    {
        int index = table.FindIndex(g => g.AsSpan().SequenceEqual(ids));
        if (index >= 0) return (byte)index;
        if (table.Count >= 256) throw new InvalidOperationException("Classic matrix group limit reached.");
        table.Add(ids);
        return (byte)(table.Count-1);
    }

    private static void SetInfluence(Span<ushort> row, ushort bone, int target)
    {
        int other = 0, used = 0;
        for (int i = 0; i < 4; i++)
            if (row[i] != bone && row[4+i] != 0) { other += row[4+i]; used++; }
        if (target < 255 && other == 0) throw new InvalidOperationException("A blend needs another weighted bone.");
        if (used == 4 && target is > 0 and < 255) throw new InvalidOperationException("All four influences are in use.");
        Span<ushort> next = stackalloc ushort[8];
        next.Clear();
        int slot = 0, accumulated = 0, assigned = 0;
        if (target > 0)
        {
            next[slot] = bone;
            next[4+slot++] = (ushort)target;
        }
        for (int i = 0; i < 4 && target < 255; i++)
        {
            if (row[i] == bone || row[4+i] == 0) continue;
            accumulated += row[4+i];
            int rounded = (accumulated*(255-target) + other/2)/other;
            if (rounded == assigned) continue;
            next[slot] = row[i];
            next[4+slot++] = (ushort)(rounded-assigned);
            assigned = rounded;
        }
        next.CopyTo(row);
    }

    private static void WriteGroups(BinaryWriter writer, Geoset mesh)
    {
        writer.Write("GNDX"u8); writer.Write(mesh.Groups.Length); writer.Write(mesh.Groups);
        writer.Write("MTGC"u8); writer.Write(mesh.Matrices.Length);
        foreach (var group in mesh.Matrices) writer.Write(group.Length);
        writer.Write("MATS"u8); writer.Write(mesh.Matrices.Sum(g => g.Length));
        foreach (var group in mesh.Matrices) foreach (int node in group) writer.Write(node);
    }
}
