using System.Buffers.Binary;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // SEQS stores absolute intervals. GEOS stores optional bounds by sequence ordinal.
    private byte[] RewriteSequences(byte[] input, bool motionOnly)
    {
        var clips = _sequences!;
        using var stream = new MemoryStream(input,false);
        var index = MdxIndex.Read(stream);
        int originalCount = (int)index.Chunks.FirstOrDefault(c => c.Tag == "SEQS").Size / 132;
        bool remap = !motionOnly && (originalCount != clips.Length || clips.Where((s,i) => s.Source != i).Any());
        var meshes = remap ? MdxGeometry.Read(stream,index) : null;
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        void Size(int pos) => BinaryPrimitives.WriteInt32LittleEndian(output.GetBuffer().AsSpan(pos),(int)output.Position-pos-4);
        void WriteClips()
        {
            writer.Write("SEQS"u8); writer.Write(clips.Length*132);
            foreach (var clip in clips) writer.Write(clip.Data);
        }
        writer.Write("MDLX"u8);
        bool insert = !index.Chunks.Any(c => c.Tag == "SEQS");
        int meshId = 0;
        foreach (var chunk in index.Chunks)
        {
            if (insert && chunk.Tag is not ("VERS" or "MODL")) { WriteClips(); insert = false; }
            if (chunk.Tag == "SEQS") { WriteClips(); continue; }
            int start = (int)chunk.DataOffset, end = start+(int)chunk.Size;
            if (meshes == null || chunk.Tag != "GEOS") writer.Write(input,start-8,end-start+8);
            else
            {
                writer.Write("GEOS"u8);
                int chunkSize = (int)output.Position;
                writer.Write(0);
                for (int p = start; p < end;)
                {
                    if (meshId >= meshes.Count || meshes[meshId].PositionOffset != p+12)
                        throw new InvalidDataException("Unknown geoset layout.");
                    var mesh = meshes[meshId++];
                    int limit = p + BinaryPrimitives.ReadInt32LittleEndian(input.AsSpan(p));
                    int countPos = p + mesh.MaterialOffset + 40 + (index.Version > 800 ? 84 : 0);
                    int count = BinaryPrimitives.ReadInt32LittleEndian(input.AsSpan(countPos));
                    if (count != 0 && count != originalCount)
                        throw new InvalidOperationException("Geoset bounds do not match the clip list.");
                    if (output.Length + limit-p + (clips.Length-count)*28L > MaxEditBytes)
                        throw new InvalidDataException("Sequence bounds exceed the editing limit.");
                    int size = (int)output.Position;
                    writer.Write(0);
                    writer.Write(input,p+4,countPos-p-4);
                    writer.Write(clips.Length);
                    foreach (var clip in clips)
                        writer.Write(input,clip.Source >= 0 && clip.Source < count ? countPos+4+28*clip.Source : countPos-28,28);
                    int rest = countPos+4+count*28;
                    writer.Write(input,rest,limit-rest);
                    BinaryPrimitives.WriteInt32LittleEndian(output.GetBuffer().AsSpan(size),(int)output.Position-size);
                    p = limit;
                }
                Size(chunkSize);
            }
            if (output.Length > MaxEditBytes) throw new InvalidDataException("Sequence data exceeds the editing limit.");
        }
        if (insert) WriteClips();
        return output.ToArray();
    }
}
