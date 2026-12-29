using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public sealed partial class ModelAssets
{
    private readonly Dictionary<(int,int),int> _uvIds=[];
    private readonly Dictionary<(int,int),MdxMotion.Track> _opacityTracks=[];
    private readonly List<MdxMotion.Track[]> _uvTracks=[];
    private readonly List<uint> _globalTimes=[];
    private readonly Dictionary<int,int> _chosenLayers=[];
    private int _animationBudget=250_000;
    public bool HasAnimatedLayers=>_opacityTracks.Count!=0 || _uvIds.Count!=0 && _uvTracks.Count!=0;

    private MdxMotion.Track ReadAnimation(BinaryReader reader,long end,string tag)
    {
        var stream=reader.BaseStream;
        if (end-stream.Position<12) throw new InvalidDataException("Short animation header.");
        int count=reader.ReadInt32();
        uint mode=reader.ReadUInt32();
        int global=reader.ReadInt32();
        int components=tag switch { "KMTA"=>1,"KTAR"=>4,_=>3 };
        int stride=4+4*components*(mode>1 ? 3 : 1);
        if (mode>3 || count<0 || count>_animationBudget || (long)count*stride>end-stream.Position)
            throw new InvalidDataException("Invalid material animation range.");
        _animationBudget-=count;
        float Number()
        {
            float value=reader.ReadSingle();
            return float.IsFinite(value) ? value : throw new InvalidDataException("Invalid animation component.");
        }
        Vector4 Value()=>new(Number(),components>1 ? Number() : 0,components>1 ? Number() : 0,components==4 ? Number() : 0);
        var keys=new MdxMotion.Key[count];
        for (int i=0;i<count;i++)
        {
            int ms=reader.ReadInt32();
            if (i>0 && ms<keys[i-1].Time) throw new InvalidDataException("Unsorted material keys.");
            keys[i]=new(ms,Value(),mode>1 ? Value() : default,mode>1 ? Value() : default);
        }
        return new(tag=="KTAR" ? "KGRT" : tag,mode,global,keys);
    }

    private void ReadUvTracks(BinaryReader reader,MdxIndex index)
    {
        var stream=reader.BaseStream;
        foreach (var c in index.Chunks.Where(c=>c.Tag is "TXAN" or "GLBS"))
        {
            stream.Position=c.DataOffset;
            long end=c.DataOffset+c.Size;
            if (end>stream.Length) throw new InvalidDataException("Truncated texture animation.");
            while (stream.Position<end)
            {
                if (end-stream.Position<4) throw new InvalidDataException("Short texture animation.");
                if (c.Tag=="GLBS")
                {
                    if (_globalTimes.Count>=65536) throw new InvalidDataException("Too many global sequences.");
                    _globalTimes.Add(reader.ReadUInt32());
                    continue;
                }
                long start=stream.Position,limit=start+reader.ReadUInt32();
                if (limit<stream.Position || limit>end || _uvTracks.Count>=16384)
                    throw new InvalidDataException("Invalid TXAN record.");
                List<MdxMotion.Track> tracks=[];
                while (stream.Position<limit)
                {
                    if (limit-stream.Position<4) throw new InvalidDataException("Short TXAN track.");
                    var tag=Encoding.ASCII.GetString(reader.ReadBytes(4));
                    if (tag is not ("KTAT" or "KTAR" or "KTAS") || tracks.Count>=3)
                        throw new InvalidDataException("Unknown TXAN track.");
                    tracks.Add(ReadAnimation(reader,limit,tag));
                }
                _uvTracks.Add(tracks.ToArray());
            }
        }
    }

    public (Matrix3x2 UV,float Alpha) SampleMaterial(uint material,MotionClip clip,long elapsed)
    {
        if (!_chosenLayers.TryGetValue((int)material,out int layer)) return (Matrix3x2.Identity,1);
        var key=((int)material,layer);
        float alpha=_opacityTracks.TryGetValue(key,out var opacity)
            ? opacity.Sample(clip,elapsed,_globalTimes,Vector4.One).X : 1;
        alpha=float.IsFinite(alpha) ? Math.Clamp(alpha,0,1) : 1;
        if (!_uvIds.TryGetValue(key,out int id) || (uint)id>=_uvTracks.Count) return (Matrix3x2.Identity,alpha);
        Vector2 translation=default,scale=Vector2.One;
        float angle=0;
        foreach (var track in _uvTracks[id])
        {
            var v=track.Sample(clip,elapsed,_globalTimes,track.Tag switch
            {
                "KTAS"=>Vector4.One,"KGRT"=>Vector4.UnitW,_=>Vector4.Zero
            });
            if (track.Tag=="KTAT") translation=new(v.X,v.Y);
            if (track.Tag=="KTAS") scale=new(v.X,v.Y);
            if (track.Tag=="KGRT") angle=2*MathF.Atan2(v.Z,v.W);
        }
        var center=new Vector2(.5f);
        return (Matrix3x2.CreateScale(scale,center)*Matrix3x2.CreateRotation(angle,center)*
            Matrix3x2.CreateTranslation(translation),alpha);
    }
}
