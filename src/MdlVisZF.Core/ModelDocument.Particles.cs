using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public enum ParticleDisplay { Head, Tail, Both }

public sealed record ParticleSource(string Name,int Id,int Parent,Vector3 Pivot,int Texture,
    float Speed,float Variation,float Latitude,float Gravity,float Life,float Rate,float Length,float Width,
    bool Animated)
{
    public ParticleDisplay Display { get; init; }
    public float TailLength { get; init; }
    public bool Squirt { get; init; }
    internal bool NodeAnimated { get; init; }
    internal EffectTracks Tracks { get; init; } = EffectTracks.Empty;
    public ParticleRamp Ramp { get; init; } = ParticleStyle.Sparks.Ramp;

    public (Vector3 Head,Vector3 Tail) Trajectory(float age,float seed)
    {
        float angle=MathF.Sin(seed*5)*Latitude*MathF.PI/180;
        float speed=Speed*(1+Variation*MathF.Cos(seed*3));
        float radial=speed*MathF.Sin(angle);
        var velocity=new Vector3(MathF.Cos(seed)*radial,MathF.Sin(seed)*radial,speed*MathF.Cos(angle));
        var origin=Pivot+new Vector3(Width*.5f*MathF.Sin(seed*2),Length*.5f*MathF.Cos(seed*7),0);
        var head=origin+velocity*age-Vector3.UnitZ*(.5f*Gravity*age*age);
        return (head,head-(velocity-Vector3.UnitZ*(Gravity*age))*TailLength);
    }
}

public sealed partial class ModelDocument
{
    private sealed record ParticleEdit(int Index,ParticleSource? Before,ParticleSource After)
        : Entry(int.MinValue,512L+(Before!=null && Before.Tracks!=After.Tracks ?
            64L*(Before.Tracks.Count+After.Tracks.Count) : 0));
    private readonly List<ParticleSource> _particles = [];
    private readonly List<(int Chunk,int Start,int Relative)> _particleLocations = [];
    private readonly HashSet<int> _changedParticles = [];
    private readonly List<ParticleSource> _originalParticles = [];
    public IReadOnlyList<ParticleSource> Particles => _particles.AsReadOnly();
    public string? ParticleWarning { get; private set; }
    public int LastParticle { get; private set; }
    private int AddedParticles => _particles.Count-_originalParticles.Count;
    private int NextNodeId => Math.Max(_particles.Select(n=>n.Id+1).Concat(_ribbons.Select(n=>n.Id+1)).Concat(_volumes.Select(v=>v.Id+1)).DefaultIfEmpty().Max(),
        Motion.Nodes.Select(n=>n.Id+1).DefaultIfEmpty().Max());

    private void ReadParticles()
    {
        using var input = new MemoryStream(_source,false);
        ParticleWarning = ReadEmitters(input,_index,_particles,_particleLocations,null);
        _originalParticles.AddRange(_particles);
    }

    internal static string? ReadEmitters(Stream input,MdxIndex index,List<ParticleSource> items,
        List<(int Chunk,int Start,int Relative)>? locations,List<ParticleStyle>? styles)
    {
        int budget = EffectTracks.KeyLimit;
        if (!index.Chunks.Any(c=>c.Tag=="PRE2")) return null;
        try
        {
            using var r = new BinaryReader(input,Encoding.UTF8,true);
            var pivots = new List<Vector3>();
            Vector3 Point() => new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            foreach (var c in index.Chunks.Where(c=>c.Tag=="PIVT"))
            {
                if (c.Size%12!=0 || c.Size/12 > 65536-pivots.Count) throw new InvalidDataException();
                input.Position = c.DataOffset;
                while (input.Position<c.DataOffset+c.Size) pivots.Add(Point());
            }
            int chunk = 0;
            foreach (var c in index.Chunks.Where(c=>c.Tag=="PRE2"))
            {
                input.Position = c.DataOffset;
                long end = c.DataOffset+c.Size;
                while (input.Position<end)
                {
                    long start = input.Position;
                    if (end-start<271 || items.Count>=4096) throw new InvalidDataException();
                    long limit = start+r.ReadUInt32();
                    long node = input.Position;
                    long data = node+r.ReadUInt32();
                    if (limit>end || data<node+96 || data+171>limit) throw new InvalidDataException();
                    string name = Encoding.UTF8.GetString(r.ReadBytes(80)).Split('\0')[0];
                    int id = r.ReadInt32(), parent = r.ReadInt32();
                    if ((uint)id>=65536) throw new InvalidDataException();
                    input.Position = data+155;
                    int texture = r.ReadInt32();
                    bool squirt = r.ReadInt32()!=0;
                    input.Position = data+44;
                    var display=(ParticleDisplay)r.ReadInt32();
                    float tail=r.ReadSingle();
                    input.Position = data;
                    var item = new ParticleSource(name,id,parent,id<pivots.Count ? pivots[id] : default,texture,
                        r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),
                        r.ReadSingle(),r.ReadSingle(),data+171<limit || data>node+96);
                    locations?.Add((chunk,(int)(start-c.DataOffset),(int)(data-c.DataOffset)));
                    var style=ParticleStyle.Read(r);
                    input.Position=data+171;
                    var tracks=EffectTracks.Read(r,limit,ref budget);
                    items.Add(item with { Ramp=style.Ramp, Display=display, TailLength=tail, Squirt=squirt,
                        Tracks=tracks, NodeAnimated=data>node+96 });
                    styles?.Add(style);
                    input.Position = limit;
                }
                chunk++;
            }
            return null;
        }
        catch (InvalidDataException)
        {
            items.Clear();
            locations?.Clear();
            styles?.Clear();
            return "Invalid PRE2 layout · preserved read-only";
        }
    }

    private void RestoreParticle(int index,ParticleSource? source)
    {
        LastParticle = index;
        if (source == null) _particles.RemoveAt(index);
        else if (index == _particles.Count) _particles.Add(source);
        else _particles[index] = source;
        if (index < _originalParticles.Count && source != _originalParticles[index]) _changedParticles.Add(index);
        else _changedParticles.Remove(index);
    }

    private void ChangeParticle(int index,ParticleSource? before,ParticleSource after)
    {
        if (before == after) return;
        RestoreParticle(index,after);
        try { Rebuild(); }
        catch { RestoreParticle(index,before); throw; }
        Remember(new ParticleEdit(index,before,after));
    }

    public int AddParticle(Vector3 pivot,int parent,int texture)
    {
        if (ParticleWarning != null || _particles.Count>=4096 || !Finite(pivot) ||
            _index.Chunks.Any(c=>c.Tag=="BPOS" && c.Size>0))
            throw new InvalidOperationException("Cannot extend this pivot or bind table.");
        if (parent!=-1 && !Motion.Nodes.Any(n=>n.Id==parent)) throw new InvalidOperationException("Invalid parent.");
        if (texture<0 || texture>=TextureCount)
            throw new InvalidOperationException("Select an existing texture.");
        long next = Math.Max(NextNodeId,_index.Chunks.Where(c=>c.Tag=="PIVT").Sum(c=>(long)c.Size/12));
        if (next>=65536) throw new InvalidOperationException("Pivot limit reached.");
        int index = _particles.Count;
        ChangeParticle(index,null,new($"Sparks.{next:000}",(int)next,parent,pivot,texture,65,.25f,22,55,1.2f,20,4,4,false));
        return index;
    }

    public void EditParticle(int index,ParticleSource value)
    {
        var old = _particles[index];
        if (value.Ramp!=old.Ramp) value.Ramp.Validate();
        if (value.Squirt && (!old.Squirt || value.Rate!=old.Rate) && value.Rate!=MathF.Truncate(value.Rate))
            throw new InvalidOperationException("Use a whole particle count per burst.");
        if (value.Display!=old.Display && !Enum.IsDefined(value.Display) ||
            !value.TailLength.Equals(old.TailLength) && (!float.IsFinite(value.TailLength) || value.TailLength<0))
            throw new InvalidOperationException("Choose Head, Tail or Both and a non-negative tail duration.");
        var changed = old with { Display=value.Display,TailLength=value.TailLength,Squirt=value.Squirt,
            Ramp=value.Ramp,Speed=value.Speed,Variation=value.Variation,Latitude=value.Latitude,
            Gravity=value.Gravity,Life=value.Life,Rate=value.Rate,Length=value.Length,Width=value.Width,Texture=value.Texture };
        if (changed!=value || !Finite(new(value.Speed,value.Variation,value.Latitude)) ||
            !Finite(new(value.Gravity,value.Life,value.Rate)) || !float.IsFinite(value.Length) || !float.IsFinite(value.Width) ||
            value.Life<=0 || value.Rate<0 || value.Length<0 || value.Width<0 ||
            value.Texture!=old.Texture && (value.Texture<0 || value.Texture>=TextureCount))
            throw new InvalidOperationException("Check lifetime, rate, size and texture ID.");
        ChangeParticle(index,old,value);
    }

    private byte[] WriteParticles(byte[] data)
    {
        if (_changedParticles.Count==0 && AddedParticles==0) return data;
        using var buffer = new MemoryStream(data,false);
        var chunks = MdxIndex.Read(buffer).Chunks.Where(c=>c.Tag=="PRE2").ToArray();
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        void Values(ParticleSource e)
        {
            writer.Write(e.Speed); writer.Write(e.Variation); writer.Write(e.Latitude); writer.Write(e.Gravity);
            writer.Write(e.Life); writer.Write(e.Rate); writer.Write(e.Length); writer.Write(e.Width);
        }
        var patches = new List<(int Offset,int OldLength,EffectTracks Tracks)>();
        int added=_particles.Skip(_originalParticles.Count).Sum(e=>271+e.Tracks.ParticleBytes);
        long total=data.Length+(long)added+(chunks.Length==0?8:0);
        foreach (int i in _changedParticles.Order())
        {
            var (chunk,start,relative) = _particleLocations[i];
            int p = (int)chunks[chunk].DataOffset+relative;
            var fx=_particles[i];
            var original=_originalParticles[i];
            if (fx.Tracks!=original.Tracks)
            {
                int oldLength=original.Tracks.ParticleBytes;
                int delta=fx.Tracks.ParticleBytes-oldLength;
                patches.Add((p+171,oldLength,fx.Tracks));
                total+=delta;
                Resize(data,(int)chunks[chunk].DataOffset+start,delta);
                Resize(data,(int)chunks[chunk].DataOffset-4,delta);
            }
            output.Position = 0;
            Values(fx);
            if (fx.Display!=original.Display) BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(p+44),(int)fx.Display);
            if (!fx.TailLength.Equals(original.TailLength)) BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(p+48),fx.TailLength);
            if (fx.Squirt!=original.Squirt) BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(p+159),fx.Squirt?1:0);
            output.GetBuffer().AsSpan(0,32).CopyTo(data.AsSpan(p));
            if (_particles[i].Ramp!=_originalParticles[i].Ramp)
            {
                var ramp=_particles[i].Ramp;
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(p+32),ramp.Filter);
                output.Position=0;
                ramp.Write(writer);
                output.GetBuffer().AsSpan(0,55).CopyTo(data.AsSpan(p+52));
            }
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(p+155),_particles[i].Texture);
        }
        if (patches.Count==0 && added==0) return data;
        if (total>MaxEditBytes) throw new InvalidDataException("Editing limit exceeded.");
        static void Resize(byte[] bytes,int at,int delta)
        {
            var size=bytes.AsSpan(at,4);
            BinaryPrimitives.WriteInt32LittleEndian(size,checked(BinaryPrimitives.ReadInt32LittleEndian(size)+delta));
        }
        output.SetLength(0);
        int insert=data.Length;
        if (chunks.Length!=0)
        {
            var last=chunks[^1];
            insert=(int)(last.DataOffset+last.Size);
            Resize(data,(int)last.DataOffset-4,added);
        }
        // Positions refer to the unmodified input. Copy each gap exactly once.
        int cursor=0;
        foreach (var patch in patches)
        {
            writer.Write(data,cursor,patch.Offset-cursor);
            patch.Tracks.WriteParticles(writer);
            cursor=patch.Offset+patch.OldLength;
        }
        writer.Write(data,cursor,insert-cursor);
        if (chunks.Length==0) { writer.Write("PRE2"u8); writer.Write(added); }
        foreach (var e in _particles.Skip(_originalParticles.Count))
        {
            writer.Write(271+e.Tracks.ParticleBytes); writer.Write(96);
            byte[] name = Encoding.UTF8.GetBytes(e.Name);
            writer.Write(name); writer.Write(new byte[80-name.Length]);
            writer.Write(e.Id); writer.Write(e.Parent); writer.Write(0x1000);
            Values(e);
            writer.Write(e.Ramp.Filter); writer.Write(1); writer.Write(1); writer.Write((int)e.Display);
            writer.Write(e.TailLength);
            e.Ramp.Write(writer);
            for (int i=0;i<4;i++) { writer.Write(0); writer.Write(0); writer.Write(1); }
            writer.Write(e.Texture); writer.Write(e.Squirt?1:0); writer.Write(0); writer.Write(0);
            e.Tracks.WriteParticles(writer);
        }
        writer.Write(data,insert,data.Length-insert);
        return output.ToArray();
    }
}
