using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public sealed record RibbonSource(string Name,int Id,int Parent,Vector3 Pivot,float Above,float Below,
    float Alpha,Vector3 Color,float Life,int Tile,int Rate,int Rows,int Columns,int Material,float Gravity,bool Animated)
{
    internal EffectTracks Tracks { get; init; } = EffectTracks.Empty;
    public int ChannelCount=>Tracks.Items.Length;
}

public readonly record struct RibbonFrame(float Above,float Below,float Alpha,Vector3 Color,int Tile,bool Visible);

public sealed partial class MdxMotion
{
    public RibbonFrame SampleRibbon(RibbonSource source,int clipIndex,long milliseconds,long? globalTime=null)
    {
        var frame=new RibbonFrame(source.Above,source.Below,source.Alpha,source.Color,source.Tile,true);
        if ((uint)clipIndex>=Clips.Count || milliseconds<0) return frame;
        var clip=Clips[clipIndex];
        long local=LocalTime(clip,milliseconds,milliseconds>clip.End-clip.Start);
        foreach (var track in source.Tracks.Items)
        {
            long time=track.Global>=0 ? globalTime ?? milliseconds : local;
            float Scalar(float fallback)=>track.Sample(clip,time,_durations,new(fallback,0,0,0)).X;
            switch (track.Tag)
            {
                case "KRVS": frame=frame with { Visible=Scalar(1)>0 }; break;
                case "KRHA": frame=frame with { Above=Scalar(source.Above) }; break;
                case "KRHB": frame=frame with { Below=Scalar(source.Below) }; break;
                case "KRAL": frame=frame with { Alpha=Math.Clamp(Scalar(source.Alpha),0,1) }; break;
                case "KRCO":
                    var rgb=track.Sample(clip,time,_durations,new(source.Color,0));
                    frame=frame with { Color=Vector3.Clamp(new(rgb.X,rgb.Y,rgb.Z),Vector3.Zero,Vector3.One) };
                    break;
                case "KRTX": frame=frame with { Tile=(int)Scalar(source.Tile) }; break;
            }
        }
        return frame;
    }
}

public sealed partial class ModelDocument
{
    public const int RibbonHistory=int.MinValue+2;
    private sealed record RibbonEdit(int Index,RibbonSource? Before,RibbonSource After) : Entry(RibbonHistory,512);
    private readonly List<RibbonSource> _ribbons=[];
    private readonly List<(int Chunk,int Offset,RibbonSource Source)> _initialRibbons=[];
    public IReadOnlyList<RibbonSource> Ribbons => _ribbons.AsReadOnly();
    public int LastRibbon { get; private set; }
    public string? RibbonWarning { get; private set; }
    private int AddedRibbons=>_ribbons.Count-_initialRibbons.Count;
    private bool RibbonChanges=>AddedRibbons!=0 || _initialRibbons.Where((x,i)=>x.Source!=_ribbons[i]).Any();

    private void ReadRibbons()
    {
        if (!_index.Chunks.Any(c=>c.Tag=="RIBB")) return;
        using var stream=new MemoryStream(_source,false);
        using var reader=new BinaryReader(stream);
        Vector3 Vector()=>new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
        try
        {
            var pivots=new List<Vector3>();
            foreach (var chunk in _index.Chunks.Where(c=>c.Tag=="PIVT"))
            {
                if (chunk.Size%12!=0 || pivots.Count+chunk.Size/12>65536) throw new InvalidDataException();
                stream.Position=chunk.DataOffset;
                for (int i=0;i<chunk.Size/12;i++) pivots.Add(Vector());
            }
            int ordinal=0,budget=EffectTracks.KeyLimit;
            foreach (var chunk in _index.Chunks.Where(c=>c.Tag=="RIBB"))
            {
                stream.Position=chunk.DataOffset;
                long end=stream.Position+chunk.Size;
                while (stream.Position<end)
                {
                    long start=stream.Position;
                    if (end-start<152 || _ribbons.Count>=4096) throw new InvalidDataException();
                    long limit=start+reader.ReadUInt32();
                    long node=stream.Position,data=node+reader.ReadUInt32();
                    if (limit>end || data<node+96 || data+52>limit) throw new InvalidDataException();
                    string name=Encoding.UTF8.GetString(reader.ReadBytes(80)).Split('\0')[0];
                    int id=reader.ReadInt32(),parent=reader.ReadInt32();
                    if ((uint)id>=65536) throw new InvalidDataException();
                    stream.Position=data;
                    var value=new RibbonSource(name,id,parent,id<pivots.Count ? pivots[id] : default,
                        reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),Vector(),reader.ReadSingle(),
                        reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),
                        reader.ReadSingle(),node+96!=data || data+52!=limit)
                    { Tracks=EffectTracks.Read(reader,limit,ref budget,ribbon:true) };
                    _initialRibbons.Add((ordinal,(int)(data-chunk.DataOffset),value));
                    _ribbons.Add(value);
                    stream.Position=limit;
                }
                ordinal++;
            }
        }
        catch (InvalidDataException)
        {
            _ribbons.Clear();
            _initialRibbons.Clear();
            RibbonWarning="Invalid RIBB layout · preserved read-only";
        }
    }

    private void RestoreRibbon(int index,RibbonSource? source)
    {
        LastRibbon=index;
        if (source==null) _ribbons.RemoveAt(index);
        else if (index==_ribbons.Count) _ribbons.Add(source);
        else _ribbons[index]=source;
    }

    private void ChangeRibbon(int index,RibbonSource? before,RibbonSource after)
    {
        if (before==after) return;
        using var stream=new MemoryStream(_source,false);
        int materials=ModelAssets.Read(stream,_index).MaterialCount+ImportedMaterials;
        if (!Finite(after.Pivot) || !Finite(new(after.Above,after.Below,after.Gravity)) ||
            !Finite(after.Color) || Vector3.Clamp(after.Color,Vector3.Zero,Vector3.One)!=after.Color ||
            !(after.Alpha is >=0 and <=1) || !float.IsFinite(after.Life) || after.Life<=0 ||
            after.Rate<0 || after.Rows is <1 or >1024 || after.Columns is <1 or >1024 ||
            (uint)after.Tile>=after.Rows*after.Columns || (uint)after.Material>=materials)
            throw new InvalidOperationException("Check ribbon size, life, opacity, atlas tile and material.");
        RestoreRibbon(index,after);
        try { Rebuild(); }
        catch { RestoreRibbon(index,before); throw; }
        Remember(new RibbonEdit(index,before,after));
    }

    public int AddRibbon(int parent,Vector3 pivot,int material=0)
    {
        if (RibbonWarning!=null || _ribbons.Count>=4096 || _index.Chunks.Any(c=>c.Tag=="BPOS" && c.Size>0))
            throw new InvalidOperationException("Cannot extend this pivot or bind table.");
        if (parent!=-1 && !Motion.Nodes.Any(n=>n.Id==parent)) throw new InvalidOperationException("Invalid parent.");
        long next=Math.Max(NextNodeId,_index.Chunks.Where(c=>c.Tag=="PIVT").Sum(c=>(long)c.Size/12));
        if (next>=65536) throw new InvalidOperationException("Pivot limit reached.");
        int index=_ribbons.Count;
        ChangeRibbon(index,null,new($"Trail.{next:000}",(int)next,parent,pivot,6,6,.85f,Vector3.One,.5f,0,30,1,1,material,0,false));
        return index;
    }

    public void EditRibbon(int index,RibbonSource value)
    {
        var old=_ribbons[index];
        if (value.Name!=old.Name || value.Id!=old.Id || value.Parent!=old.Parent ||
            value.Pivot!=old.Pivot || value.Animated!=old.Animated || value.Tracks!=old.Tracks)
            throw new InvalidOperationException("Ribbon node identity is read-only.");
        ChangeRibbon(index,old,value);
    }

    private byte[] WriteRibbons(byte[] data)
    {
        if (!RibbonChanges) return data;
        using var file=new MemoryStream(data,false);
        var chunks=MdxIndex.Read(file).Chunks.Where(c=>c.Tag=="RIBB").ToArray();
        using var output=new MemoryStream();
        using var w=new BinaryWriter(output);
        void Values(RibbonSource r)
        {
            w.Write(r.Above); w.Write(r.Below); w.Write(r.Alpha);
            w.Write(r.Color.X); w.Write(r.Color.Y); w.Write(r.Color.Z);
            w.Write(r.Life); w.Write(r.Tile); w.Write(r.Rate);
            w.Write(r.Rows); w.Write(r.Columns); w.Write(r.Material); w.Write(r.Gravity);
        }
        for (int i=0;i<_initialRibbons.Count;i++)
        {
            var (chunk,offset,original)=_initialRibbons[i];
            if (_ribbons[i]==original) continue;
            output.Position=0;
            Values(_ribbons[i]);
            output.GetBuffer().AsSpan(0,52).CopyTo(data.AsSpan((int)chunks[chunk].DataOffset+offset));
        }
        if (AddedRibbons==0) return data;
        if (data.Length+152L*AddedRibbons+8>MaxEditBytes) throw new InvalidDataException("Editing limit exceeded.");
        output.SetLength(0);
        int insert=data.Length;
        if (chunks.Length==0)
        {
            w.Write(data); w.Write("RIBB"u8); w.Write(152*AddedRibbons);
        }
        else
        {
            var last=chunks[^1];
            insert=(int)(last.DataOffset+last.Size);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan((int)last.DataOffset-4),last.Size+(uint)(152*AddedRibbons));
            w.Write(data,0,insert);
        }
        foreach (var r in _ribbons.Skip(_initialRibbons.Count))
        {
            w.Write(152); w.Write(96);
            byte[] name=Encoding.UTF8.GetBytes(r.Name);
            w.Write(name); w.Write(new byte[80-name.Length]);
            w.Write(r.Id); w.Write(r.Parent); w.Write(0x4000);
            Values(r);
        }
        w.Write(data,insert,data.Length-insert);
        return output.ToArray();
    }
}
