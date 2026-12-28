using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Rows point into the immutable source mesh, even after several pastes and deletions.
    private sealed record Fragment(int Id, Geoset Mesh, int[] Selected, Vector3 Offset, HashSet<int>? Faces = null);
    private Fragment? _clipboard;
    public bool CanPaste(int id) => _clipboard?.Id == id;

    private int[] Selection(int id, IEnumerable<int> selection)
    {
        int n = Meshes[id].Positions.Length;
        var rows = selection.Distinct().Order().ToArray();
        if (rows.Length == 0 || rows[0] < 0 || rows[^1] >= n)
            throw new InvalidOperationException("Select vertices first.");
        return rows;
    }

    public void CopyVertices(int id, IEnumerable<int> selection, IEnumerable<int>? faces = null) =>
        _clipboard = new(id, Meshes[id], Selection(id, selection), Offset(Meshes[id]), faces?.ToHashSet());

    public void MoveVertices(int id, IEnumerable<int> selection, Vector3 delta)
    {
        var mesh = Meshes[id];
        var positions = mesh.Positions.ToArray();
        var offset = Offset(mesh);
        var selected = Selection(id, selection);
        if (delta == Vector3.Zero) return;
        foreach (int i in selected)
        {
            positions[i] += delta;
            if (!Finite(positions[i] + offset)) throw new ArgumentOutOfRangeException(nameof(delta));
        }
        Commit(id, mesh with { Positions = positions }, offset);
    }

    public void DeleteVertices(int id, IEnumerable<int> selection, bool cut = false)
    {
        var mesh = Meshes[id];
        var selected = Selection(id, selection);
        var remove = selected.ToHashSet();
        int[] keep = Enumerable.Range(0, mesh.Positions.Length).Where(i => !remove.Contains(i)).ToArray();
        var fragment = new Fragment(id, mesh, selected, Offset(mesh));
        Remap(id, keep, null);
        if (cut) _clipboard = fragment;
    }

    public int[] PasteVertices(int id)
    {
        if (_clipboard is not { } clip || clip.Id != id)
            throw new InvalidOperationException("Copy vertices from this geoset first.");
        return Duplicate(id, clip);
    }

    public int[] DuplicateVertices(int id, IEnumerable<int> selection, IEnumerable<int>? faces = null) =>
        Duplicate(id, new(id, Meshes[id], Selection(id, selection), Offset(Meshes[id]), faces?.ToHashSet()));

    private int[] Duplicate(int id, Fragment clip)
    {
        int n = Meshes[id].Positions.Length;
        if (n + clip.Selected.Length > 65536 ||
            Meshes.Sum(m => m.Positions.Length) + clip.Selected.Length > 1_000_000)
            throw new InvalidOperationException("Vertex limit reached.");
        Remap(id, Enumerable.Range(0, n).ToArray(), clip);
        return Enumerable.Range(n, clip.Selected.Length).ToArray();
    }

    private void Remap(int id, int[] keep, Fragment? paste)
    {
        var mesh = Meshes[id];
        var offset = Offset(mesh);
        int n = keep.Length + (paste?.Selected.Length ?? 0);
        int[] rows = new int[n];
        Vector2[] uv = Original[id].UV.IsEmpty ? [] : new Vector2[n];
        Vector3[] positions = new Vector3[n];
        int[] counts = new int[mesh.PrimitiveCounts.Length];
        var faces = new List<ushort>();
        int cursor = 0;
        int available = 3_000_000 - Meshes.Sum(m => m.Indices.Length) + mesh.Indices.Length;
        void Append(Geoset source, int[] keys, Vector3 shift, HashSet<int>? filter = null)
        {
            int[] map = new int[source.Positions.Length];
            Array.Fill(map, -1);
            foreach (int key in keys)
            {
                if (uv.Length > 0) uv[cursor] = source.UV.Span[key];
                rows[cursor] = source.Rows?[key] ?? key;
                positions[cursor] = source.Positions.Span[key] + shift;
                if (!Finite(positions[cursor] + offset)) throw new InvalidOperationException("Position out of range.");
                map[key] = cursor++;
            }
            int i = 0;
            var indices = source.Indices.Span;
            for (int group = 0; group < counts.Length; group++)
            {
                int end = i + source.PrimitiveCounts[group];
                for (; i < end; i += 3)
                {
                    if (filter != null && !filter.Contains(i/3)) continue;
                    int a = map[indices[i]], b = map[indices[i+1]], c = map[indices[i+2]];
                    if (a < 0 || b < 0 || c < 0) continue;
                    if (faces.Count + 3 > available || Math.Max(a, Math.Max(b,c)) > ushort.MaxValue)
                        throw new InvalidOperationException("Triangle index limit reached.");
                    faces.Add((ushort)a);
                    faces.Add((ushort)b);
                    faces.Add((ushort)c);
                    counts[group] += 3;
                }
            }
        }
        Append(mesh, keep, default);
        if (paste != null) Append(paste.Mesh, paste.Selected, paste.Offset - offset, paste.Faces);
        // All primitive groups are triangle lists. Keep copied faces in the same group.
        if (paste != null && counts.Length > 1)
        {
            var combined = faces.ToArray();
            faces.Clear();
            int first = 0, second = mesh.Indices.Length;
            for (int g = 0; g < counts.Length; g++)
            {
                int len = mesh.PrimitiveCounts[g];
                faces.AddRange(combined.AsSpan(first, len));
                faces.AddRange(combined.AsSpan(second, counts[g] - len));
                first += len;
                second += counts[g] - len;
            }
        }
        StoreTopology(id, rows, positions, counts, faces, uv, keep, paste);
    }

    private void StoreTopology(int id, int[] rows, Vector3[] positions, int[] counts, List<ushort> faces, Vector2[] uv,
        int[]? kept = null, Fragment? paste = null)
    {
        var mesh = Meshes[id];
        int n = rows.Length;
        var offset = Offset(mesh);
        if (Meshes.Sum(m => m.Indices.Length) - mesh.Indices.Length + faces.Count > 3_000_000)
            throw new InvalidOperationException("Triangle limit reached.");
        if (positions.Any(p => !Finite(p + offset))) throw new InvalidOperationException("Position out of range.");
        var original = Original[id];
        bool editedGroups = mesh.EditedGroups || paste?.Mesh.EditedGroups == true;
        bool editedSkin = mesh.EditedSkin || paste?.Mesh.EditedSkin == true;
        byte[] bindings = editedGroups || original.Groups.Length == original.Positions.Length ? new byte[n] : [];
        ushort[] skin = editedSkin || original.Skin.Length == original.Positions.Length * 8 ? new ushort[n * 8] : [];
        var groups = mesh.Matrices.ToList();
        var remap = new Dictionary<byte,byte>();
        for (int i = 0; i < n; i++)
        {
            bool copied = paste != null && i >= kept!.Length;
            Geoset source = copied ? paste!.Mesh : mesh;
            int key = copied ? paste!.Selected[i-kept!.Length] : kept?[i] ?? i;
            if (bindings.Length != 0)
            {
                if (key >= source.Groups.Length) throw new InvalidDataException("Missing vertex group.");
                byte group = source.Groups[key];
                if (copied && editedGroups && !ReferenceEquals(mesh.Matrices, source.Matrices))
                {
                    if (!mesh.CompleteGroups || !source.CompleteGroups || group >= source.Matrices.Length)
                        throw new InvalidDataException("Cannot merge incomplete groups.");
                    if (!remap.TryGetValue(group, out byte mapped))
                        remap[group] = mapped = GroupIndex(groups, source.Matrices[group]);
                    group = mapped;
                }
                bindings[i] = group;
            }
            if (skin.Length > 0) Array.Copy(source.Skin,key*8,skin,i*8,8);
        }
        var updated = mesh with { Rows = rows, Positions = positions, Indices = faces.ToArray(),
            PrimitiveCounts = counts, UV = uv, Groups = bindings, Skin = skin, Matrices = groups.ToArray(),
            EditedGroups = editedGroups, EditedSkin = editedSkin,
            RigidBone = paste == null || mesh.RigidBone == paste.Mesh.RigidBone ? mesh.RigidBone : null };
        // Validate the complete binary layout and size before touching history or the clipboard.
        Rebuild(id, updated);
        Commit(id, updated, offset);
    }
}
