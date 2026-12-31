using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class MdxMotion
{
    internal long NextStart => Math.Max(Clips.Select(c => (long)c.End).DefaultIfEmpty(-150).Max(),
        _tracks.Values.SelectMany(t => t).Where(t => t.Global < 0 && t.Keys.Length > 0)
            .Select(t => (long)t.PlaybackKeys[^1].Time).DefaultIfEmpty(-150).Max()) + 150;

    internal Dictionary<int,byte[]> RemapClip(int index, MotionClip? target, bool copy)
    {
        var old = Clips[index];
        if (old.End > int.MaxValue || Clips.Where((_,i) => i != index).Any(c => c.Start <= old.End && c.End >= old.Start))
            throw new InvalidOperationException("Overlapping or out-of-range clips cannot be retimed.");
        if (target != null && Clips.Where((_,i) => i != index || copy).Any(c => c.Start <= target.End && c.End >= target.Start))
            throw new InvalidOperationException("Duration overlaps another clip. Duplicate to a free interval first.");
        int Map(int time)
        {
            long length = old.End - old.Start;
            long offset = time - (long)old.Start;
            return (int)(target!.Start + (length == 0 ? 0 : (offset * (target.End-target.Start) + length/2) / length));
        }
        var changes = new Dictionary<int,byte[]>();
        foreach (var (id, tracks) in _tracks)
        {
            var result = new List<Track>();
            bool edited = false;
            foreach (var track in tracks)
            {
                if (track.Global >= 0) { result.Add(track); continue; }
                bool touched = false;
                var keys = new List<Key>();
                int previous = -1;
                foreach (var key in track.Keys)
                {
                    bool inside = key.Time >= old.Start && key.Time <= old.End;
                    if (!inside && target != null && key.Time >= target.Start && key.Time <= target.End)
                        throw new InvalidOperationException("Destination contains keys outside the clip.");
                    if (!inside || copy) keys.Add(key);
                    if (!inside) continue;
                    track.RequireOrderedKeys();
                    touched = edited = true;
                    if (target == null) continue;
                    int time = Map(key.Time);
                    if (time <= previous) throw new InvalidOperationException("Key collision. Choose a longer duration.");
                    previous = time;
                    keys.Add(key with { Time = time });
                }
                if (!touched) result.Add(track);
                else if (keys.Count > 0)
                    result.Add(track with { Keys = keys.OrderBy(k => k.Time).ToArray() });
            }
            if (edited) changes.Add(id, Encode(result));
        }
        return changes;
    }

    public sealed record BonePose(Vector4 Move, Vector4 Rotate, Vector4 Scale);

    public BonePose CopyPose(int bone, int clip, long ms) => new(
        LocalValue(bone, PoseChannel.Move, clip, ms), LocalValue(bone, PoseChannel.Rotate, clip, ms),
        LocalValue(bone, PoseChannel.Scale, clip, ms));

    internal byte[] PastePose(int bone, int clip, long ms, BonePose pose)
    {
        int time = KeyTime(clip, ms);
        if (Clips.Where((_,i) => i != clip).Any(c => c.Start <= Clips[clip].End && c.End >= Clips[clip].Start))
            throw new InvalidOperationException("Overlapping clip ranges are read-only.");
        var result = _tracks[bone].ToList();
        foreach (var (channel, v) in new[] { (PoseChannel.Move,pose.Move), (PoseChannel.Rotate,pose.Rotate), (PoseChannel.Scale,pose.Scale) })
        {
            var track = LocalTrack(bone, channel);
            if (!float.IsFinite(v.LengthSquared()) || channel == PoseChannel.Rotate && v.LengthSquared() < 1e-12f)
                throw new InvalidOperationException("Invalid pose.");
            if (track == null) { track = new(TagOf(channel),1,-1,[]); result.Add(track); }
            if (track.Keys.Count(k => k.Time == time) > 1) throw new InvalidOperationException("Multiple keys at this time.");
            var value = channel == PoseChannel.Rotate ? Vector4.Normalize(v) : v;
            result[result.IndexOf(track)] = track with { Keys = track.Keys.Where(k => k.Time != time)
                .Append(new Key(time,value,default,default)).OrderBy(k => k.Time).ToArray() };
        }
        return Encode(result);
    }
}
