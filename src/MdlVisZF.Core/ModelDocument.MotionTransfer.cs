namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Match independent skeletons only by names unique in each model. Numeric IDs are file-local.
    private IEnumerable<(RigNode From,RigNode To)> MatchBones(MdxMotion source)
    {
        static Dictionary<string,RigNode> Unique(MdxMotion motion) => motion.Nodes
            .Where(n => !n.Helper && !string.IsNullOrWhiteSpace(n.Name))
            .GroupBy(n => n.Name,StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key,g => g.Single(),StringComparer.OrdinalIgnoreCase);
        var targets = Unique(Motion);
        foreach (var (name,node) in Unique(source))
            if (targets.TryGetValue(name,out var target)) yield return (node,target);
    }

    public int PasteRigPose(MdxMotion source, int sourceClip, long sourceMs, int clip, long ms)
    {
        var tracks = new Dictionary<int,byte[]>();
        foreach (var (from,to) in MatchBones(source))
            tracks.Add(to.Id,Motion.PastePose(to.Id,clip,ms,source.CopyPose(from.Id,sourceClip,sourceMs)));
        if (tracks.Count == 0) throw new InvalidOperationException("No unique matching bones.");
        CommitBatch(_sequences,tracks,clip,clip);
        return tracks.Count;
    }

    public (int Clip,int Matched) ImportBoneClip(MdxMotion source, int sourceClip, string name)
    {
        var list = Sequences();
        if (list.Count >= 4096) throw new InvalidOperationException("Clip limit reached.");
        CheckTiming();
        var original = source.Clips[sourceClip];
        if (original.End > int.MaxValue) throw new InvalidOperationException("Source times exceed the editing range.");
        var clip = MakeClip(-1,name,Motion.NextStart,(int)(original.End-original.Start),original.Loop);
        var changes = new Dictionary<int,byte[]>();
        foreach (var (from,to) in MatchBones(source))
            if (Motion.ImportBone(source,from.Id,to.Id,original,clip) is byte[] data) changes.Add(to.Id,data);
        if (changes.Count == 0) throw new InvalidOperationException("No matching bones with local keys.");
        list.Add(Record(BlankSequence(),clip));
        CommitBatch([..list],changes,-1,list.Count-1);
        return (list.Count-1,changes.Count);
    }
}

public sealed partial class MdxMotion
{
    internal byte[]? ImportBone(MdxMotion source, int from, int to, MotionClip original, MotionClip clip)
    {
        var tracks = _tracks[to].ToList();
        bool changed = false;
        foreach (var track in source._tracks[from])
        {
            if (track.Global >= 0) continue;
            var incoming = track.Keys.Where(k => k.Time >= original.Start && k.Time <= original.End)
                .Select(k => k with { Time = (int)(k.Time - original.Start + clip.Start) }).ToArray();
            if (incoming.Length == 0) continue;
            var index = tracks.FindIndex(t => t.Tag == track.Tag);
            if (source._tracks[from].Count(t => t.Tag == track.Tag) != 1 || tracks.Count(t => t.Tag == track.Tag) > 1)
                throw new InvalidOperationException("Ambiguous bone tracks.");
            if (index < 0) tracks.Add(track with { Keys = incoming });
            else
            {
                var old = tracks[index];
                if (old.Global >= 0 || old.Mode != track.Mode)
                    throw new InvalidOperationException("Target interpolation or global sequence differs.");
                tracks[index] = old with { Keys = [..old.Keys,..incoming] };
            }
            changed = true;
        }
        return changed ? Encode(tracks) : null;
    }
}
