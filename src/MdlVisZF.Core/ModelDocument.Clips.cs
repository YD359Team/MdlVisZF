using System.Buffers.Binary;
using System.Text;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    private sealed record Sequence(byte[] Data, int Source);
    private Sequence[]? _sequences;
    private sealed record Batch(Sequence[]? Clips, Dictionary<int,byte[]?> Tracks, int Selected)
    {
        public long Cost => 128L + (Clips?.Length ?? 0)*180L + Tracks.Values.Sum(v => 48L + (v?.Length ?? 0));
    }
    private sealed record BatchChange(Batch Before, Batch After, bool ClipsChanged)
        : Entry(-1, Before.Cost + After.Cost);
    public int? LastClipChange { get; private set; }

    private void RestoreBatch(Batch batch)
    {
        _sequences = batch.Clips;
        foreach (var (id,data) in batch.Tracks) RestoreKeys(id,data);
        _motion = null;
    }

    private void CommitBatch(Sequence[]? clips, Dictionary<int,byte[]> tracks, int from, int to)
    {
        var before = new Batch(_sequences, tracks.Keys.ToDictionary(id => id, id => _keys.GetValueOrDefault(id)), from);
        var after = new Batch(clips, tracks.ToDictionary(p => p.Key, p => (byte[]?)p.Value), to);
        var change = new BatchChange(before,after,clips != _sequences);
        var previous = Motion;
        RestoreBatch(after);
        try { _ = Motion; ExportGeometry(); }
        catch { RestoreBatch(before); _motion = previous; throw; }
        Remember(change);
    }

    public void PastePose(int bone, int clip, long ms, MdxMotion.BonePose pose) =>
        ChangeKeys(bone, Motion.PastePose(bone,clip,ms,pose));

    private List<Sequence> Sequences()
    {
        if (_sequences != null) return [.. _sequences];
        _ = Motion;
        var chunks = _index.Chunks.Where(c => c.Tag == "SEQS").ToArray();
        if (chunks.Length > 1) throw new InvalidOperationException("Multiple SEQS blocks are read-only.");
        var list = new List<Sequence>();
        if (chunks.Length != 0)
            for (int i = 0; i < Motion.Clips.Count; i++)
                list.Add(new(_source.AsSpan((int)chunks[0].DataOffset + 132*i,132).ToArray(),i));
        return list;
    }

    private void CheckTiming()
    {
        if (_particles.Any(p=>p.Animated))
            throw new InvalidOperationException("Timing edits unavailable for PRE2. Rename and loop are available.");
        foreach (var chunk in _index.Chunks)
        {
            if (chunk.Size == 0) continue;
            // The live PRE2 list accounts for both inserted and removed tracks.
            if (chunk.Tag=="PRE2" && ParticleWarning==null) continue;
            // Non-skeletal blocks can contain static objects as well as local
            // animation. Conservatively protect track signatures inside those blocks.
            if (chunk.Tag is not ("MTLS" or "GEOA" or "ATCH" or "EVTS" or "PREM" or "PRE2" or
                "CORN" or "RIBB" or "LITE" or "CAMS" or "CLID" or "TXAN")) continue;
            var data = _source.AsSpan((int)chunk.DataOffset,(int)chunk.Size);
            bool unsupported = false;
            for (int i = 0; i <= data.Length-4; i++)
            {
                if (data[i] != 'K' || !char.IsAsciiLetterUpper((char)data[i+1]) ||
                    !(char.IsAsciiLetterUpper((char)data[i+2]) || data[i+2]=='2') || !char.IsAsciiLetterUpper((char)data[i+3])) continue;
                unsupported = true;
                break;
            }
            if (unsupported) throw new InvalidOperationException($"Timing edits unavailable for {chunk.Tag}. Rename and loop are available.");
        }
    }

    private MotionClip MakeClip(int except, string name, long start, int duration, bool loop)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Any(char.IsControl) || Encoding.UTF8.GetByteCount(name) > 79)
            throw new InvalidOperationException("Use a clip name of 1–79 UTF-8 bytes.");
        if (Motion.Clips.Where((_,i) => i != except).Any(c => c.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Choose a unique clip name.");
        if (duration < 1 || start < 0 || start + duration > int.MaxValue)
            throw new InvalidOperationException("Invalid clip duration or time range.");
        return new(name,(uint)start,(uint)(start+duration),loop);
    }

    private static Sequence Record(Sequence source, MotionClip clip)
    {
        var bytes = source.Data.ToArray();
        bytes.AsSpan(0,80).Clear();
        Encoding.UTF8.GetBytes(clip.Name,bytes.AsSpan(0,80));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(80),clip.Start);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(84),clip.End);
        bytes[92] = (byte)((bytes[92] & ~1) | (clip.Loop ? 0 : 1));
        return new(bytes,source.Source);
    }

    private Sequence BlankSequence()
    {
        var source = new Sequence(new byte[132],-1);
        var model = _index.Chunks.FirstOrDefault(c => c.Tag == "MODL" && c.Size is 372 or 376);
        if (model.Size > 0) _source.AsSpan((int)model.DataOffset+(int)model.Size-32,28).CopyTo(source.Data.AsSpan(104));
        return source;
    }

    public int AddClip(string name, int duration, bool loop = true, int duplicate = -1)
    {
        var list = Sequences();
        if (list.Count >= 4096) throw new InvalidOperationException("Clip limit reached.");
        CheckTiming();
        var clip = MakeClip(-1,name,Motion.NextStart,duration,loop);
        var source = duplicate >= 0 ? list[duplicate] : BlankSequence();
        list.Add(Record(source,clip));
        CommitBatch([..list],duplicate < 0 ? [] : Motion.RemapClip(duplicate,clip,true),duplicate,list.Count-1);
        return list.Count-1;
    }

    public void EditClip(int index, string name, int duration, bool loop)
    {
        var list = Sequences();
        var old = Motion.Clips[index];
        var clip = MakeClip(index,name,old.Start,duration,loop);
        if (clip == old) return;
        if (clip.End != old.End) CheckTiming();
        list[index] = Record(list[index],clip);
        CommitBatch([..list],clip.End == old.End ? [] : Motion.RemapClip(index,clip,false),index,index);
    }

    public void DeleteClip(int index)
    {
        var list = Sequences();
        CheckTiming();
        list.RemoveAt(index);
        CommitBatch([..list],Motion.RemapClip(index,null,false),index,Math.Min(index,list.Count-1));
    }
}
