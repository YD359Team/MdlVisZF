namespace MdlVisZF.Core;

public enum ParticleChannel { Rate, Visibility, Speed, Variation, Latitude, Gravity, Length, Width }

public readonly record struct ParticleKey(int Milliseconds,float Value);

public sealed partial class ModelDocument
{
    private static string ParticleTag(ParticleChannel channel) => channel switch
    {
        ParticleChannel.Rate=>"KP2E", ParticleChannel.Visibility=>"KP2V", ParticleChannel.Speed=>"KP2S",
        ParticleChannel.Variation=>"KP2R", ParticleChannel.Latitude=>"KP2L", ParticleChannel.Gravity=>"KP2G",
        ParticleChannel.Length=>"KP2N", ParticleChannel.Width=>"KP2W",
        _=>throw new ArgumentOutOfRangeException(nameof(channel))
    };

    private static MdxMotion.Track? EditableTrack(ParticleSource source,string tag)
    {
        var track=source.Tracks.Find(tag);
        if (!source.Tracks.Complete) throw new InvalidOperationException("Unknown or ambiguous emitter data · read only");
        if (track is { Global: not -1 }) throw new InvalidOperationException("Global channel · read only");
        if (track is { Mode: >1 }) throw new InvalidOperationException("Spline channel · read only");
        return track;
    }

    public ParticleKey[] ParticleKeys(int index,ParticleChannel channel,int clipIndex)
    {
        var track=EditableTrack(_particles[index],ParticleTag(channel));
        var clip=Motion.Clips[clipIndex];
        if (track==null) return [];
        return track.Keys.Where(k=>k.Time>=clip.Start && k.Time<=clip.End)
            .Select(k=>new ParticleKey(k.Time-(int)clip.Start,k.Value.X)).ToArray();
    }

    public float ParticleValue(int index,ParticleChannel channel,int clipIndex,long milliseconds)
    {
        var fx=_particles[index];
        var clip=Motion.Clips[clipIndex];
        var track=EditableTrack(fx,ParticleTag(channel));
        float fallback=channel switch
        {
            ParticleChannel.Rate=>fx.Rate, ParticleChannel.Visibility=>1,
            ParticleChannel.Speed=>fx.Speed, ParticleChannel.Variation=>fx.Variation,
            ParticleChannel.Latitude=>fx.Latitude, ParticleChannel.Gravity=>fx.Gravity,
            ParticleChannel.Length=>fx.Length, _=>fx.Width
        };
        // Burst counts are discrete, even when the file uses linear interpolation.
        if (channel==ParticleChannel.Rate && fx.Squirt)
        {
            long time=clip.Start+milliseconds;
            if (track!=null)
            {
                int lo=0,hi=track.Keys.Length;
                while (lo<hi)
                {
                    int mid=(lo+hi)/2;
                    var key=track.Keys[mid];
                    if (key.Time==time) return key.Value.X;
                    if (key.Time<time) lo=mid+1;
                    else hi=mid;
                }
            }
            return fallback;
        }
        return track==null ? fallback : track.Sample(clip,milliseconds,[],new(fallback,0,0,0)).X;
    }

    public void SetParticleKey(int index,ParticleChannel channel,int clipIndex,long milliseconds,float? value)
    {
        var source=_particles[index];
        string tag=ParticleTag(channel);
        var track=EditableTrack(source,tag);
        var clip=Motion.Clips[clipIndex];
        if (milliseconds<0 || milliseconds>clip.End-clip.Start || clip.Start+milliseconds>int.MaxValue)
            throw new InvalidOperationException("Choose a frame within the clip.");
        int time=(int)(clip.Start+milliseconds);
        if (Motion.Clips.Where((_,i)=>i!=clipIndex).Any(c=>c.Start<=time && time<=c.End))
            throw new InvalidOperationException("This frame belongs to multiple clips.");
        if (value is float n && (!float.IsFinite(n) ||
            channel==ParticleChannel.Visibility && (n<0 || n>1) ||
            channel is ParticleChannel.Rate or ParticleChannel.Width or ParticleChannel.Length && n<0 ||
            source.Squirt && channel==ParticleChannel.Rate && n!=MathF.Truncate(n)))
            throw new InvalidOperationException("Check the value, visibility range (0–1) or whole burst count.");

        var keys=track?.Keys.ToList() ?? [];
        int at=keys.FindIndex(k=>k.Time>=time);
        if (at<0) at=keys.Count;
        bool exists=at<keys.Count && keys[at].Time==time;
        if (value is float number)
        {
            var key=new MdxMotion.Key(time,new(number,0,0,0),default,default);
            if (exists) keys[at]=key;
            else
            {
                if (_particles.Sum(p=>p.Tracks.Count)>=EffectTracks.KeyLimit)
                    throw new InvalidOperationException("Particle key limit reached.");
                keys.Insert(at,key);
            }
        }
        else if (exists) keys.RemoveAt(at);
        else throw new InvalidOperationException("No key at this frame.");

        var tracks=source.Tracks.Items.ToList();
        bool step=channel==ParticleChannel.Visibility || channel==ParticleChannel.Rate && source.Squirt;
        var replacement=new MdxMotion.Track(tag,track?.Mode ?? (step?0u:1u),-1,[..keys]);
        if (track==null) tracks.Add(replacement);
        else if (keys.Count==0) tracks.Remove(track);
        else tracks[tracks.IndexOf(track)]=replacement;
        ChangeParticle(index,source,source with { Tracks=new([..tracks],true), Animated=source.NodeAnimated || tracks.Count>0 });
    }
}
