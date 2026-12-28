namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    private RigNode[]? _bones;

    private RigNode[] Bones()
    {
        if (_bones != null) return _bones;
        using var stream = new MemoryStream(_source, false);
        return _bones = MdxMotion.Read(stream, _index).Nodes.Where(n => !n.Helper).ToArray();
    }

    private RigNode? UniqueBone(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var matches = Bones().Where(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private string? RigidName(Geoset mesh, int[] keys)
    {
        int first = keys[0], bone = -1;
        if (mesh.Skin.Length == mesh.Positions.Length * 8)
        {
            for (int i = first*8; i < first*8+4; i++)
                if (mesh.Skin[i+4] != 0) { bone = mesh.Skin[i]; break; }
        }
        else if (first < mesh.Groups.Length && mesh.Groups[first] < mesh.Matrices.Length)
            bone = mesh.Matrices[mesh.Groups[first]].FirstOrDefault(-1);
        if (bone < 0 || keys.Any(i => mesh.Weight(i, bone) != 1)) return null;
        var source = Bones().FirstOrDefault(n => n.Id == bone);
        return UniqueBone(source?.Name)?.Name;
    }

    public bool BindMesh(int id, int bone)
    {
        if (!Bones().Any(n => n.Id == bone)) throw new InvalidOperationException("Choose a bone from this model.");
        var mesh = Meshes[id];
        if (mesh.Positions.IsEmpty) throw new InvalidOperationException("No vertices to bind.");
        if (mesh.Skin.Length > 0 && bone > (_index.Version >= 1400 ? ushort.MaxValue : byte.MaxValue))
            throw new InvalidOperationException("Bone ID exceeds this SKIN format.");
        if (mesh.RigidBone == bone) return false;
        var bound = Rigid(mesh with { Rows = SourceRows(mesh) }, bone);
        Rebuild(id, bound);
        Commit(id, bound, Offset(mesh));
        return true;
    }

    private static Geoset Rigid(Geoset mesh, int bone)
    {
        int count = mesh.Positions.Length;
        ushort[] skin = [];
        if (mesh.Skin.Length != 0)
        {
            if (mesh.Skin.Length != count * 8) throw new InvalidDataException("Incomplete SKIN data.");
            skin = new ushort[count * 8];
            for (int i = 0; i < skin.Length; i += 8)
            {
                skin[i] = checked((ushort)bone);
                skin[i + 4] = 255;
            }
        }
        return mesh with { RigidBone = bone, Groups = new byte[count], Matrices = [[bone]], Skin = skin };
    }
}
