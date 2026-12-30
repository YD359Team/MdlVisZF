namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    /// <summary>Blend each touched SKIN row toward the mean of itself and its indexed neighbors.</summary>
    public int SmoothSkin(int id, IReadOnlyDictionary<int,float> strengths)
    {
        if (strengths.Values.Any(s => !float.IsFinite(s) || s < 0 || s > 1))
            throw new InvalidOperationException("Invalid brush strength.");
        return FilterSkin(id, Selection(id, strengths.Keys), strengths);
    }

    /// <summary>Normalize existing influences without sampling neighbors. Null targets the whole mesh.</summary>
    public int NormalizeSkin(int id, IEnumerable<int>? selection = null) =>
        FilterSkin(id, selection == null ? Enumerable.Range(0, Meshes[id].Positions.Length).ToArray() :
            Selection(id, selection), null);

    private int FilterSkin(int id, int[] keys, IReadOnlyDictionary<int,float>? strengths)
    {
        var mesh = Meshes[id];
        if (!mesh.HasSkin || mesh.Skin.Length != mesh.Positions.Length * 8)
            throw new InvalidOperationException("This tool requires complete HD skin weights.");
        var known = Bones().Select(node => node.Id).ToHashSet();
        var adjacent = new Dictionary<int,HashSet<int>>();
        if (strengths != null)
        {
            foreach (int i in keys)
                if (strengths[i] > 0) adjacent.Add(i, []);
            if (adjacent.Count == 0) return 0;
            var rows = mesh.Indices.Span;
            for (int i = 0; i < rows.Length; i++)
            {
                int a = rows[i], b = rows[MeshConnectivity.Next(i)];
                if (a == b) continue;
                if (adjacent.TryGetValue(a, out var from)) from.Add(b);
                if (adjacent.TryGetValue(b, out var to)) to.Add(a);
            }
        }

        // Always read the pre-stroke snapshot. Even shared neighbors are sampled only once per row.
        var skin = mesh.Skin.ToArray();
        var values = new Dictionary<ushort,double>();
        void Sample(int row, double factor)
        {
            var weights = mesh.Skin.AsSpan(row*8, 8);
            int total = weights[4] + weights[5] + weights[6] + weights[7];
            if (total == 0) throw new InvalidOperationException($"Vertex {row} has no weights. Bind it first.");
            for (int j = 0; j < 4; j++)
            {
                if (weights[4+j] == 0) continue;
                ushort bone = weights[j];
                if (!known.Contains(bone)) throw new InvalidOperationException($"Vertex {row} references missing bone {bone}.");
                values[bone] = values.GetValueOrDefault(bone) + factor * weights[4+j] / total;
            }
        }

        int changed = 0;
        foreach (int i in keys)
        {
            values.Clear();
            if (strengths == null) Sample(i, 1);
            else
            {
                if (!adjacent.TryGetValue(i, out var neighbors)) continue;
                double amount = strengths[i];
                double each = amount / (neighbors.Count + 1);
                Sample(i, 1 - amount + each);
                foreach (int j in neighbors) Sample(j, each);
            }
            if (WriteNormalized(skin.AsSpan(i*8,8), values)) changed++;
        }
        if (changed == 0) return 0;
        var updated = mesh with { Skin = skin, EditedSkin = true, Rows = SourceRows(mesh), RigidBone = null };
        Rebuild(id, updated);
        Commit(id, updated, Offset(mesh));
        return changed;
    }

    private static bool WriteNormalized(Span<ushort> row, Dictionary<ushort,double> values)
    {
        // Keep the four strongest influences, breaking ties by bone ID.
        Span<(ushort Bone, double Amount)> top = stackalloc (ushort,double)[4];
        int n = 0;
        foreach (var (bone, amount) in values)
        {
            int k = 0;
            while (k < n && (top[k].Amount > amount || top[k].Amount == amount && top[k].Bone < bone)) k++;
            if (k == 4) continue;
            for (int j = Math.Min(3,n); j > k; j--) top[j] = top[j-1];
            top[k] = (bone,amount);
            n = Math.Min(n+1,4);
        }
        double total = 0;
        for (int k = 0; k < n; k++) total += top[k].Amount;
        Span<ushort> result = stackalloc ushort[8];
        result.Clear();
        int slot = 0, assigned = 0;
        double cumulative = 0;
        for (int k = 0; k < n; k++)
        {
            cumulative += top[k].Amount;
            int next = (int)Math.Round(255 * cumulative / total);
            if (next == assigned) continue;
            result[slot] = top[k].Bone;
            result[4+slot++] = (ushort)(next-assigned);
            assigned = next;
        }
        // A no-op must preserve existing slot order and unused IDs byte-for-byte.
        int matches = 0, used = 0;
        for (int k = 0; k < 4; k++)
        {
            if (row[4+k] == 0) continue;
            used++;
            for (int j = 0; j < slot; j++)
                if (result[j] == row[k] && result[4+j] == row[4+k]) matches |= 1 << j;
        }
        if (used == slot && matches == (1 << slot) - 1) return false;
        result.CopyTo(row);
        return true;
    }
}
