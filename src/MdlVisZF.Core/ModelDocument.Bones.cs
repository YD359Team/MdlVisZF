namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    private HashSet<int>? _bones;

    public bool BindMesh(int id, int bone)
    {
        if (_bones == null)
        {
            using var stream = new MemoryStream(_source, false);
            _bones = MdxMotion.Read(stream, _index).Nodes.Where(n => !n.Helper).Select(n => n.Id).ToHashSet();
        }
        if (!_bones.Contains(bone)) throw new InvalidOperationException("Choose a bone from this model.");
        var mesh = Meshes[id];
        if (mesh.Positions.IsEmpty) throw new InvalidOperationException("No vertices to bind.");
        if (!mesh.Skin.AsSpan().IsEmpty && bone > (_index.Version >= 1400 ? ushort.MaxValue : byte.MaxValue))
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
