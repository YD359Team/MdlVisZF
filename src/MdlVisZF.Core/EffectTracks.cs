using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

// Keep the arrays immutable. An undo entry shares all tracks except the edited one.
internal sealed class EffectTracks(MdxMotion.Track[] items,bool complete) : IEquatable<EffectTracks>
{
    internal static readonly EffectTracks Empty = new([],true);
    internal const int KeyLimit = 250_000;
    internal MdxMotion.Track[] Items { get; } = items;
    internal bool Complete { get; } = complete;
    internal int Count => Items.Sum(t=>t.Keys.Length);
    internal MdxMotion.Track? Find(string tag) => Array.Find(Items,t=>t.Tag==tag);

    internal static EffectTracks Read(BinaryReader reader,long limit,ref int budget,bool ribbon=false)
    {
        if (reader.BaseStream.Position==limit) return Empty;
        var tracks=new List<MdxMotion.Track>();
        bool valid=true;
        int Int()=>reader.ReadInt32();
        float Number()
        {
            float value=reader.ReadSingle();
            if (float.IsFinite(value)) return value;
            valid=false;
            return 0;
        }
        // An unknown field has no independent length. Never search ahead for a tag.
        while (limit-reader.BaseStream.Position>=16 && tracks.Count<(ribbon?6:8))
        {
            string tag=Encoding.ASCII.GetString(reader.ReadBytes(4));
            bool known=ribbon ? tag is "KRVS" or "KRHA" or "KRHB" or "KRAL" or "KRCO" or "KRTX" :
                tag is "KP2V" or "KP2E" or "KP2S" or "KP2R" or "KP2L" or "KP2W" or "KP2G" or "KP2N";
            int count=Int(),mode=Int(),global=Int();
            int stride=4+(tag=="KRCO"?12:4)*(mode>1?3:1);
            if (!known || tracks.Any(t=>t.Tag==tag) || (uint)mode>3 || (uint)count>budget ||
                (long)count*stride>limit-reader.BaseStream.Position) return new([..tracks],false);
            budget-=count;
            var keys=new MdxMotion.Key[count];
            Vector4 Value()=>tag switch
            {
                "KRTX"=>new(reader.ReadUInt32(),0,0,0),
                "KRCO"=>new(Number(),Number(),Number(),0),
                _=>new(Number(),0,0,0)
            };
            for (int i=0;i<count;i++)
            {
                int time=Int();
                if (time<0 || i>0 && time<keys[i-1].Time) return new([..tracks],false);
                if (i>0 && time==keys[i-1].Time) valid=false;
                keys[i]=new(time,Value(),mode>1?Value():default,mode>1?Value():default);
            }
            tracks.Add(new(tag,(uint)mode,global,keys));
        }
        return new([..tracks],valid && limit==reader.BaseStream.Position);
    }

    // Only complete PRE2 blocks can be rewritten. Every PRE2 channel has scalar float values.
    internal int ParticleBytes => Items.Sum(t=>16+t.Keys.Length*(t.Mode>1?16:8));

    internal void WriteParticles(BinaryWriter writer)
    {
        if (!Complete) throw new InvalidOperationException("Unrecognized particle tracks.");
        foreach (var t in Items)
        {
            writer.Write(Encoding.ASCII.GetBytes(t.Tag));
            writer.Write(t.Keys.Length);
            writer.Write(t.Mode);
            writer.Write(t.Global);
            foreach (var key in t.Keys)
            {
                writer.Write(key.Time);
                writer.Write(key.Value.X);
                if (t.Mode<=1) continue;
                writer.Write(key.In.X);
                writer.Write(key.Out.X);
            }
        }
    }

    public bool Equals(EffectTracks? other)
    {
        if (ReferenceEquals(this,other)) return true;
        if (other==null || Complete!=other.Complete || Items.Length!=other.Items.Length) return false;
        for (int i=0;i<Items.Length;i++)
        {
            var a=Items[i];
            var b=other.Items[i];
            if (a.Tag!=b.Tag || a.Mode!=b.Mode || a.Global!=b.Global ||
                !a.Keys.AsSpan().SequenceEqual(b.Keys)) return false;
        }
        return true;
    }

    public override bool Equals(object? obj)=>obj is EffectTracks tracks && Equals(tracks);
    public override int GetHashCode()=>HashCode.Combine(Items.Length,Count,Complete);
}
