using System.Buffers.Binary;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    private sealed class References(int[] meshes)
    {
        internal readonly List<int> Animations = [];
        internal int Mesh(int id) => (uint)id < meshes.Length ? meshes[id] : id;
        internal int Animation(int id) => (uint)id < Animations.Count ? Animations[id] : id;
    }

    // BONE records end in two indices. GEOA embeds its geoset ID after color.
    // Read every animation first, since BONE may precede GEOA in the file.
    private References? ReferenceMap(int deleting = -1)
    {
        if (deleting < 0 && _original.Count(m => m.PositionOffset != 0) == _sourceOffsets.Length)
            return null;
        int[] ids = new int[_sourceOffsets.Length];
        int current = 0, retained = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = -1;
            if (current >= _original.Count || _sourceOffsets[i] != _original[current].PositionOffset) continue;
            if (current != deleting) ids[i] = retained++;
            current++;
        }
        var result = new References(ids);
        int next = 0;
        int Int(int p) => BinaryPrimitives.ReadInt32LittleEndian(_source.AsSpan(p));
        foreach (var chunk in _index.Chunks.Where(c => c.Tag is "BONE" or "GEOA"))
        {
            int p = (int)chunk.DataOffset, end = p + (int)chunk.Size;
            bool bone = chunk.Tag == "BONE";
            int tail = bone ? 8 : 0;
            while (p < end)
            {
                if (end - p < 4 || Int(p) < (bone ? 96 : 28) || Int(p) > end - p - tail)
                    throw new InvalidDataException($"Invalid {chunk.Tag} record. Cannot safely delete geometry.");
                if (!bone)
                {
                    int id = Int(p+24);
                    result.Animations.Add(id != -1 && result.Mesh(id) == -1 ? -1 : next++);
                }
                p += Int(p) + tail;
            }
        }
        return result;
    }
}
