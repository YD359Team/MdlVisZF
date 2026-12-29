using System.Numerics;
using System.Text;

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
    private readonly (int First,int Last,int Repeat)[] _tiles = new (int,int,int)[2];
    internal readonly List<MdxMotion.Track> Tracks = [];

    internal static ParticleStyle Read(BinaryReader reader,long limit,ref int budget)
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
        for (int i=0;i<2;i++) style._tiles[i] = (Int(),Int(),Int());
        reader.BaseStream.Position += 40; // tail intervals and static IDs
        while (limit-reader.BaseStream.Position>=16 && style.Tracks.Count<8)
        {
            string tag = Encoding.ASCII.GetString(reader.ReadBytes(4));
            int count=Int(),mode=Int(),global=Int();
            if (tag is not ("KP2V" or "KP2E" or "KP2S" or "KP2R" or "KP2L" or "KP2W" or "KP2G" or "KP2N") ||
                (uint)mode>3 || (uint)count>budget || (long)count*(mode>1?16:8)>limit-reader.BaseStream.Position) break;
            budget-=count;
            var keys = new MdxMotion.Key[count];
            Vector4 Value() => new(Number(),0,0,0);
            for (int i=0;i<count;i++)
            {
                int time=Int();
                if (i>0 && time<keys[i-1].Time) return style;
                keys[i]=new(time,Value(),mode>1?Value():default,mode>1?Value():default);
            }
            style.Tracks.Add(new(tag,(uint)mode,global,keys));
        }
        return style;
    }

    public ParticleRamp Ramp => new(Filter,_middle,_tints[0],_tints[1],_tints[2],_sizes);
    public (Vector4 Tint,float Size,int Tile) Frame(float age) => Frame(age,Ramp);
    public (Vector4 Tint,float Size,int Tile) Frame(float age,ParticleRamp ramp)
    {
        float _middle=ramp.Middle;
        int i = age<_middle ? 0 : 1;
        float t = i==0 ? age/_middle : _middle==1 ? 1 : (age-_middle)/(1-_middle);
        var (first,last,repeat) = _tiles[i];
        int max = Rows*Columns-1;
        first = Math.Clamp(first,0,max);
        last = Math.Clamp(last,first,max);
        float phase = t*Math.Clamp(repeat,1,1024);
        int tile = t>=1 ? last : first+(int)((phase-MathF.Floor(phase))*(last-first+1));
        var tint=i==0 ? Vector4.Lerp(ramp.Birth,ramp.Peak,t) : Vector4.Lerp(ramp.Peak,ramp.End,t);
        return (tint,float.Lerp(ramp.Sizes[i],ramp.Sizes[i+1],t),Math.Min(tile,last));
    }
}

public sealed partial class MdxMotion
{
    public ParticleSource SampleEmitter(ParticleSource source,ParticleStyle style,int clipIndex,long milliseconds,long? globalTime = null)
    {
        if ((uint)clipIndex>=Clips.Count || milliseconds<0) return source;
        var clip = Clips[clipIndex];
        long local = clip.Loop && clip.End>clip.Start && milliseconds>clip.End-clip.Start
            ? milliseconds%(clip.End-clip.Start) : Math.Min(milliseconds,clip.End-clip.Start);
        bool visible = true;
        foreach (var track in style.Tracks)
        {
            float Get(float fallback) => track.Sample(clip,track.Global>=0 ? globalTime ?? milliseconds : local,
                _durations,new(fallback,0,0,0)).X;
            switch (track.Tag)
            {
                case "KP2V": visible = Get(1)>0; break;
                case "KP2E": source=source with { Rate=Get(source.Rate) }; break;
                case "KP2S": source=source with { Speed=Get(source.Speed) }; break;
                case "KP2R": source=source with { Variation=Get(source.Variation) }; break;
                case "KP2L": source=source with { Latitude=Get(source.Latitude) }; break;
                case "KP2G": source=source with { Gravity=Get(source.Gravity) }; break;
                case "KP2W": source=source with { Width=Get(source.Width) }; break;
                case "KP2N": source=source with { Length=Get(source.Length) }; break;
            }
        }
        return visible ? source : source with { Rate=0 };
    }
}
