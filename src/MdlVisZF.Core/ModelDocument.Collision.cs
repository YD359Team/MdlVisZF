using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public enum CollisionKind { Box, Plane, Sphere, Cylinder }
public sealed record CollisionVolume(int Id,string Name,CollisionKind Kind,Vector3 A,Vector3 B,float Radius)
{
    public ModelBox Box => Kind==CollisionKind.Sphere ? new(A-new Vector3(Radius),A+new Vector3(Radius)) : new(A,B);
}

public sealed partial class ModelDocument
{
    private sealed record VolumeEdit(int Index,CollisionVolume? Before,CollisionVolume After)
        : Entry(DiagnosticsHistory,512);
    private readonly List<CollisionVolume> _volumes=[];
    private readonly List<CollisionVolume> _initialVolumes=[];
    public IReadOnlyList<CollisionVolume> Collisions => _volumes.AsReadOnly();
    public string? CollisionWarning { get; private set; }
    private bool AddedVolume => _volumes.Count>_initialVolumes.Count;

    private static void WalkVolumes(byte[] bytes,MdxIndex index,Action<int,int,CollisionKind> visit)
    {
        int Int(int p) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(p));
        int count=0;
        foreach (var chunk in index.Chunks.Where(c=>c.Tag=="CLID"))
        {
            int p=(int)chunk.DataOffset,end=p+(int)chunk.Size;
            while (p<end)
            {
                if (end-p<100 || ++count>4096) throw new InvalidDataException();
                int node=Int(p);
                if (node<96 || node>end-p-4) throw new InvalidDataException();
                var kind=(CollisionKind)Int(p+node);
                int tail=kind switch
                {
                    CollisionKind.Sphere=>20, CollisionKind.Box or CollisionKind.Plane=>28,
                    CollisionKind.Cylinder=>32, _=>throw new InvalidDataException()
                };
                if (tail>end-p-node) throw new InvalidDataException();
                visit(p,p+node+4,kind);
                p+=node+tail;
            }
        }
    }

    private void ReadVolumes()
    {
        try
        {
            WalkVolumes(_source,_index,(node,p,kind)=>
            {
                var a=ReadPoint(_source,p);
                var b=kind==CollisionKind.Sphere ? default : ReadPoint(_source,p+12);
                float r=kind is CollisionKind.Sphere or CollisionKind.Cylinder ?
                    BinaryPrimitives.ReadSingleLittleEndian(_source.AsSpan(p+(kind==CollisionKind.Sphere?12:24))) : 0;
                int id=BinaryPrimitives.ReadInt32LittleEndian(_source.AsSpan(node+84));
                if (!Finite(a) || !Finite(b) || !float.IsFinite(r) || r<0 || (uint)id>=65536)
                    throw new InvalidDataException();
                _volumes.Add(new(id,Encoding.UTF8.GetString(_source,node+4,80).Split('\0')[0],kind,a,b,r));
            });
            _initialVolumes.AddRange(_volumes);
        }
        catch (InvalidDataException)
        {
            _volumes.Clear();
            CollisionWarning="Invalid CLID · preserved read-only";
        }
    }

    private void RestoreVolume(int i,CollisionVolume? value)
    {
        if (value==null) _volumes.RemoveAt(i);
        else if (i==_volumes.Count) _volumes.Add(value);
        else _volumes[i]=value;
    }

    public void SetCollision(int index,CollisionKind kind,Vector3 a,Vector3 b,float radius=0)
    {
        if (CollisionWarning!=null || kind is not (CollisionKind.Box or CollisionKind.Sphere))
            throw new InvalidOperationException("Unsupported collision shape.");
        if (kind==CollisionKind.Sphere) b=default;
        else radius=0;
        if (!new ModelBox(a,b).Valid && kind==CollisionKind.Box ||
            kind==CollisionKind.Sphere && (!(radius>0) || !float.IsFinite(a.LengthSquared()+radius*radius)))
            throw new InvalidOperationException("Check min/max or sphere radius.");
        CollisionVolume? before=null;
        CollisionVolume after;
        if (index==-1)
        {
            if (_volumes.Count!=0 || ParticleWarning!=null ||
                _index.Chunks.Any(c=>c.Size!=0 && c.Tag is "BPOS" or "LITE" or "ATCH" or "EVTS" or "PREM" or "RIBB" or "CORN"))
                throw new InvalidOperationException("Cannot safely extend this node table.");
            long next=Math.Max(NextNodeId,_index.Chunks.Where(c=>c.Tag=="PIVT").Sum(c=>(long)c.Size/12));
            if (next>=65536) throw new InvalidOperationException("Pivot limit reached.");
            index=0;
            after=new((int)next,"Collision",kind,a,b,radius);
        }
        else
        {
            before=_volumes[index];
            if (before.Kind!=kind) throw new InvalidOperationException("Keep the original shape type.");
            after=before with { A=a,B=b,Radius=radius };
            if (before==after) return;
        }
        RestoreVolume(index,after);
        try { ExportGeometry(); }
        catch { RestoreVolume(index,before); throw; }
        Remember(new VolumeEdit(index,before,after));
    }

    private byte[] WriteVolumes(byte[] data)
    {
        if (_volumes.SequenceEqual(_initialVolumes)) return data;
        using var stream=new MemoryStream(data,false);
        var index=MdxIndex.Read(stream);
        if (AddedVolume)
        {
            var volume=_volumes[^1];
            int length=volume.Kind==CollisionKind.Box ? 124 : 116;
            var chunks=index.Chunks.Where(c=>c.Tag=="CLID").ToArray();
            int p=chunks.Length==0 ? data.Length : (int)chunks[^1].DataOffset-8;
            int extra=length+(chunks.Length==0?8:0);
            if (data.Length+extra>MaxEditBytes) throw new InvalidDataException("Collision exceeds editing limit.");
            var output=new byte[data.Length+extra];
            data.AsSpan(0,p).CopyTo(output);
            data.AsSpan(p+(chunks.Length==0?0:8)).CopyTo(output.AsSpan(p+8+length));
            "CLID"u8.CopyTo(output.AsSpan(p));
            void Int(int offset,int value) => BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(p+offset),value);
            Int(4,length); Int(8,96);
            "Collision"u8.CopyTo(output.AsSpan(p+12));
            Int(92,volume.Id); Int(96,-1); Int(100,0x2000); Int(104,(int)volume.Kind);
            data=output;
            using var check=new MemoryStream(data,false);
            index=MdxIndex.Read(check);
        }
        int i=0;
        WalkVolumes(data,index,(_,p,kind)=>
        {
            var v=_volumes[i++];
            if (i<=_initialVolumes.Count && v==_initialVolumes[i-1]) return;
            PutPoint(data,p,v.A);
            if (kind==CollisionKind.Box) PutPoint(data,p+12,v.B);
            else BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(p+12),v.Radius);
        });
        if (i!=_volumes.Count) throw new InvalidDataException("CLID count changed.");
        return data;
    }
}
