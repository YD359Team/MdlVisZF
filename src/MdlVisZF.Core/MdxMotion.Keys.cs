using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public enum PoseChannel { Move, Rotate, Scale }

public sealed partial class MdxMotion
{
    private static string TagOf(PoseChannel channel) => channel switch
    {
        PoseChannel.Move => "KGTR", PoseChannel.Rotate => "KGRT", PoseChannel.Scale => "KGSC",
        _ => throw new ArgumentOutOfRangeException(nameof(channel))
    };

    private Track? LocalTrack(int bone, PoseChannel channel)
    {
        if (!_tracks.TryGetValue(bone, out var tracks) || !_boneIds.Contains(bone))
            throw new InvalidOperationException("Select a bone.");
        var tag = TagOf(channel);
        var matches = tracks.Where(t => t.Tag == tag).ToArray();
        if (matches.Length > 1) throw new InvalidOperationException("Duplicate tracks are read-only.");
        var track = matches.FirstOrDefault();
        track?.RequireOrderedKeys();
        if (track?.Global >= 0) throw new InvalidOperationException("Global tracks are read-only.");
        if (track?.Mode > 1) throw new InvalidOperationException("Spline tracks are read-only.");
        return track;
    }

    private int KeyTime(int clip, long ms)
    {
        if ((uint)clip >= Clips.Count || ms < 0 || ms > Clips[clip].End - Clips[clip].Start ||
            Clips[clip].End > int.MaxValue) throw new InvalidOperationException("Choose a frame within the clip.");
        return (int)(Clips[clip].Start + ms);
    }

    public int[] LocalKeys(int bone, PoseChannel channel, int clip)
    {
        int start = KeyTime(clip, 0);
        return LocalTrack(bone, channel)?.Keys.Where(k => k.Time >= start && k.Time <= Clips[clip].End)
            .Select(k => k.Time - start).ToArray() ?? [];
    }

    public Func<int,float> LocalCurve(int bone,PoseChannel channel,int clip,int axis)
    {
        if ((uint)axis>2) throw new ArgumentOutOfRangeException(nameof(axis));
        if (channel == PoseChannel.Rotate)
        {
            var curve = BeginCurveEdit(bone,channel,clip);
            return ms => curve.Sample(ms)[axis];
        }
        KeyTime(clip,0);
        var track=LocalTrack(bone,channel);
        var fallback=channel==PoseChannel.Move ? Vector4.Zero : new Vector4(1,1,1,0);
        return ms=>{
            KeyTime(clip,ms);
            return (track?.Sample(Clips[clip],ms,_durations,fallback) ?? fallback)[axis];
        };
    }

    public Vector4 LocalValue(int bone, PoseChannel channel, int clip, long ms)
    {
        KeyTime(clip, ms);
        var fallback = channel == PoseChannel.Rotate ? Vector4.UnitW :
            channel == PoseChannel.Scale ? new Vector4(1,1,1,0) : Vector4.Zero;
        return LocalTrack(bone, channel)?.Sample(Clips[clip], ms, _durations, fallback) ?? fallback;
    }

    internal byte[] EditKeys(int bone, PoseChannel channel, int clip, long ms, Vector4? value, long? destination)
    {
        int time = KeyTime(clip, ms);
        var range = Clips[clip];
        if (Clips.Where((_,i) => i != clip).Any(c => c.Start <= range.End && c.End >= range.Start))
            throw new InvalidOperationException("Overlapping clip ranges are read-only.");
        var track = LocalTrack(bone, channel) ?? new Track(TagOf(channel), 1, -1, []);
        var tracks = _tracks[bone].ToList();
        var keys = track.Keys.ToList();
        int at = keys.FindIndex(k => k.Time == time);
        if (at >= 0 && at+1 < keys.Count && keys[at+1].Time == time)
            throw new InvalidOperationException("Multiple keys at this time.");
        if (value is Vector4 v)
        {
            if (!float.IsFinite(v.LengthSquared())) throw new InvalidOperationException("Invalid transform.");
            if (channel == PoseChannel.Rotate)
            {
                if (v.LengthSquared() < 1e-12f) throw new InvalidOperationException("Invalid rotation.");
                v = Vector4.Normalize(v);
            }
            if (at >= 0) keys.RemoveAt(at);
            keys.Add(new(time, v, default, default));
        }
        else
        {
            if (at < 0) throw new InvalidOperationException("No key at this time.");
            var old = keys[at];
            keys.RemoveAt(at);
            if (destination.HasValue)
            {
                int target = KeyTime(clip, destination.Value);
                if (keys.Any(k => k.Time == target)) throw new InvalidOperationException("Destination already has a key.");
                keys.Add(old with { Time = target });
            }
        }
        int index = tracks.IndexOf(track);
        if (keys.Count == 0) tracks.RemoveAt(index);
        else
        {
            var changed = track with { Keys = keys.OrderBy(k => k.Time).ToArray() };
            if (index < 0) tracks.Add(changed);
            else tracks[index] = changed;
        }

        return Encode(tracks);
    }

    private static byte[] Encode(IEnumerable<Track> tracks)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        foreach (var t in tracks)
        {
            w.Write(Encoding.ASCII.GetBytes(t.Tag));
            w.Write(t.Keys.Length); w.Write(t.Mode); w.Write(t.Global);
            void Write(Vector4 p)
            {
                w.Write(p.X); w.Write(p.Y); w.Write(p.Z);
                if (t.Tag == "KGRT") w.Write(p.W);
            }
            foreach (var k in t.Keys)
            {
                w.Write(k.Time); Write(k.Value);
                if (t.Mode > 1) { Write(k.In); Write(k.Out); }
            }
        }
        return buffer.ToArray();
    }
}
