using System.Buffers.Binary;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // BPOS stores a count and 12 little-endian floats per entry. Keep the serialized
    // order explicit: a table may contain additional entries, including cameras.
    private readonly Dictionary<int,float[]> _bindEdits = [];
    private sealed record BindEdit(int Node,int Index,float[]? Before,float[]? After) : Entry(~Node,256);

    private static int BindOffset(byte[] data,MdxIndex index,out int count)
    {
        count = 0;
        var tables = index.Chunks.Where(c => c.Tag == "BPOS").Take(2).ToArray();
        if (tables.Length == 0) return 0;
        if (tables.Length != 1 || tables[0].Size < 4) return -1;
        int offset = checked((int)tables[0].DataOffset);
        int n = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
        if (n < 0 || 4L+48L*n != tables[0].Size) return -1;
        count = n;
        return offset+4;
    }

    public int BindPoseCount => BindOffset(_source,_index,out int count) < 0 ? -1 : count;

    private float[] OriginalBind(int index)
    {
        int start = BindOffset(_source,_index,out int count);
        if ((uint)index >= count) throw new InvalidOperationException("Invalid bind matrix index.");
        var values = new float[12];
        for (int i = 0; i < 12; i++)
            values[i] = BinaryPrimitives.ReadSingleLittleEndian(_source.AsSpan(start+index*48+i*4));
        return values;
    }

    public float[] BindMatrix(int index) =>
        _bindEdits.TryGetValue(index,out var current) ? current.ToArray() : OriginalBind(index);

    public void SetBindMatrix(int node,int index,ReadOnlySpan<float> values)
    {
        if (values.Length != 12 || !Motion.Nodes.Any(n => n.Id == node && !n.Helper))
            throw new InvalidOperationException("Select a bone and enter twelve coefficients.");
        foreach (float v in values)
            if (!float.IsFinite(v)) throw new InvalidOperationException("Use finite coefficients.");
        var original = OriginalBind(index);
        var before = _bindEdits.GetValueOrDefault(index);
        if (values.SequenceEqual(before ?? original)) return;
        var after = values.SequenceEqual(original) ? null : values.ToArray();
        RestoreBind(index,after);
        Remember(new BindEdit(node,index,before,after));
    }

    private void RestoreBind(int index,float[]? values)
    {
        if (values == null) _bindEdits.Remove(index);
        else _bindEdits[index] = values;
    }

    private byte[] WriteBindMatrices(byte[] data)
    {
        if (_bindEdits.Count == 0) return data;
        using var buffer = new MemoryStream(data,false);
        int start = BindOffset(data,MdxIndex.Read(buffer),out int count);
        foreach (var (index,values) in _bindEdits)
        {
            if ((uint)index >= count) throw new InvalidDataException("Bind table changed during export.");
            for (int i = 0; i < 12; i++)
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(start+index*48+i*4),values[i]);
        }
        return data;
    }
}
