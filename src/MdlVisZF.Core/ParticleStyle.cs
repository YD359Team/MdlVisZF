using System.Numerics;

namespace MdlVisZF.Core;

public sealed class ParticleStyle
{
    internal static readonly ParticleStyle Sparks = new();
    public int Filter { get; private init; } = 1;
    public int Rows { get; private init; } = 1;
    public int Columns { get; private init; } = 1;
    private float _middle = .4f;
    private readonly Vector4[] _tints = [new(1,1,.6f,1),new(1,.6f,.1f,195f/255),new(1,.1f,0,0)];
    private Vector3 _sizes = new(3,2,.2f);
    private readonly (int First,int Last,int Repeat)[] _tiles = new (int,int,int)[4];

    internal static ParticleStyle Read(BinaryReader reader)
    {
        int Int() => reader.ReadInt32();
        float Number()
        {
            float n = reader.ReadSingle();
            return float.IsFinite(n) ? n : 0;
        }
        var style = new ParticleStyle
        {
            Filter = Int(), Rows = Math.Clamp(Int(),1,1024), Columns = Math.Clamp(Int(),1,1024)
        };
        reader.BaseStream.Position += 8; // head/tail and tail duration
        style._middle = Math.Clamp(Number(),0,1);
        for (int i=0;i<3;i++)
        {
            float b=Number(),g=Number(),r=Number();
            style._tints[i] = Vector4.Clamp(new(r,g,b,1),Vector4.Zero,Vector4.One);
        }
        for (int i=0;i<3;i++) style._tints[i].W = reader.ReadByte()/255f;
        style._sizes = new(Number(),Number(),Number());
        for (int i=0;i<4;i++) style._tiles[i] = (Int(),Int(),Int());
        return style;
    }

    public ParticleRamp Ramp => new(Filter,_middle,_tints[0],_tints[1],_tints[2],_sizes);
    public (Vector4 Tint,float Size,int Tile) Frame(float age) => Frame(age,Ramp);
    public (Vector4 Tint,float Size,int Tile) Frame(float age,ParticleRamp ramp) => Frame(age,ramp,false);
    public (Vector4 Tint,float Size,int Tile) Frame(float age,ParticleRamp ramp,bool tail)
    {
        float _middle=ramp.Middle;
        int i = age<_middle ? 0 : 1;
        float t = i==0 ? age/_middle : _middle==1 ? 1 : (age-_middle)/(1-_middle);
        var (first,last,repeat) = _tiles[tail ? i+2 : i];
        int max = Rows*Columns-1;
        first = Math.Clamp(first,0,max);
        last = Math.Clamp(last,first,max);
        float phase = t*Math.Clamp(repeat,1,1024);
        int tile = t>=1 ? last : first+(int)((phase-MathF.Floor(phase))*(last-first+1));
        var tint=i==0 ? Vector4.Lerp(ramp.Birth,ramp.Peak,t) : Vector4.Lerp(ramp.Peak,ramp.End,t);
        return (tint,float.Lerp(ramp.Sizes[i],ramp.Sizes[i+1],t),Math.Min(tile,last));
    }
}

public readonly record struct ParticleBurst(int Count,float Age,ParticleSource Source);

public sealed partial class MdxMotion
{
    // Keep the original API for callers that also hold the texture atlas.
    public ParticleSource SampleEmitter(ParticleSource source,ParticleStyle style,int clipIndex,long milliseconds,long? globalTime = null)
        => SampleEmitter(source,clipIndex,milliseconds,globalTime);

    public ParticleSource SampleEmitter(ParticleSource source,int clipIndex,long milliseconds,long? globalTime = null)
    {
        if ((uint)clipIndex>=Clips.Count || milliseconds<0 || source.Tracks.Items.Length==0) return source;
        var clip=Clips[clipIndex];
        long local=LocalTime(clip,milliseconds,milliseconds>clip.End-clip.Start);
        bool visible=true;
        float rate=source.Rate,speed=source.Speed,variation=source.Variation,latitude=source.Latitude,
            gravity=source.Gravity,width=source.Width,length=source.Length;
        foreach (var track in source.Tracks.Items)
        {
            float Get(float fallback) => track.Sample(clip,track.Global>=0 ? globalTime ?? milliseconds : local,
                _durations,new(fallback,0,0,0)).X;
            switch (track.Tag)
            {
                case "KP2V": visible=Get(1)>0; break;
                case "KP2E": rate=Get(rate); break;
                case "KP2S": speed=Get(speed); break;
                case "KP2R": variation=Get(variation); break;
                case "KP2L": latitude=Get(latitude); break;
                case "KP2G": gravity=Get(gravity); break;
                case "KP2W": width=Get(width); break;
                case "KP2N": length=Get(length); break;
            }
        }
        return source with { Rate=visible?rate:0,Speed=speed,Variation=variation,Latitude=latitude,
            Gravity=gravity,Width=width,Length=length };
    }

    // Reconstruct recent births, newest first. A hidden emitter cannot start a
    // new burst, but it does not erase the particles that were already emitted.
    public IEnumerable<ParticleBurst> SampleBursts(ParticleSource source,int clipIndex,long milliseconds,long? globalTime=null)
    {
        if (!source.Squirt || (uint)clipIndex>=Clips.Count || milliseconds<0 ||
            !(source.Life>0) || !float.IsFinite(source.Life)) yield break;
        var clip=Clips[clipIndex];
        long local=LocalTime(clip,milliseconds,milliseconds>clip.End-clip.Start);
        long clock=Math.Max(0,globalTime ?? milliseconds);
        var track=source.Tracks.Find("KP2E");
        if (track==null)
        {
            if (local*.001>=source.Life) yield break;
            var birth=SampleEmitter(source,clipIndex,0,Math.Max(0,clock-local));
            int count=BurstSize(birth.Rate);
            if (count>0) yield return new(count,local*.001f,birth);
            yield break;
        }
        long period=0;
        long cursor=clip.Start+local;
        if (track.Global>=0)
        {
            if (track.Global>=_durations.Count || _durations[track.Global]==0) yield break;
            period=_durations[track.Global];
            cursor=clock%period;
        }
        int remaining=256;
        var keys=track.Keys;
        if (keys.Length==0 || period!=0 && keys[0].Time>period) yield break;
        var visibility=source.Tracks.Find("KP2V");
        long elapsed=0;
        // Bound both rendered particles and scanned events, including zero/hidden keys.
        for (int pass=0;pass<256 && remaining>0;pass++)
        {
            int lo=0,hi=keys.Length;
            while (lo<hi)
            {
                int mid=(lo+hi)/2;
                if (keys[mid].Time<=cursor) lo=mid+1;
                else hi=mid;
            }
            for (int i=lo-1;i>=0;i--)
            {
                long age=elapsed+cursor-keys[i].Time;
                if (age>local || age*.001>=source.Life || --remaining<0) yield break;
                int count=BurstSize(keys[i].Value.X);
                if (count==0) continue;
                long birthClock=Math.Max(0,clock-age);
                if (visibility!=null && !(visibility.Sample(clip,visibility.Global>=0 ? birthClock : local-age,
                    _durations,Vector4.UnitX).X>0)) continue;
                var birth=SampleEmitter(source,clipIndex,local-age,birthClock);
                yield return new(count,age*.001f,birth);
            }
            if (period==0) yield break;
            elapsed+=cursor;
            if (elapsed>local || elapsed>clock || elapsed*.001>=source.Life) yield break;
            cursor=period;
        }
    }

    public static int BurstSize(float value)=>float.IsFinite(value)?(int)Math.Clamp(value,0,256):0;
}
