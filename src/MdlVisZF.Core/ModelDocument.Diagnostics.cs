using System.Buffers.Binary;
using System.Numerics;

namespace MdlVisZF.Core;

public readonly record struct ModelBox(Vector3 Min,Vector3 Max)
{
    public Vector3 Center => Min*.5f+Max*.5f;
    public float Radius => (Max*.5f-Min*.5f).Length();
    internal ModelBox Include(ModelBox b) => new(Vector3.Min(Min,b.Min),Vector3.Max(Max,b.Max));
    internal bool Valid => Vector3.Min(Min,Max)==Min && float.IsFinite(Min.LengthSquared()+Max.LengthSquared());
}

public sealed record BoundsReport(ModelBox? Stored,ModelBox? Rest,ModelBox? Observed,
    int Samples,int ClipsChecked,int ClipsTotal,int Candidates,IReadOnlyList<string> Findings);

public sealed partial class ModelDocument
{
    public const int DiagnosticsHistory = int.MinValue+1;
    private sealed record BoundsEdit(bool Enabled) : Entry(DiagnosticsHistory,64);
    public bool ExpandOnExport { get; private set; }

    public void SetExpandOnExport(bool enable)
    {
        if (enable==ExpandOnExport) return;
        ExpandOnExport=enable;
        Remember(new BoundsEdit(enable));
    }

    private static Vector3 ReadPoint(byte[] data,int p) => new(
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(p)),
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(p+4)),
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(p+8)));

    private static void PutPoint(byte[] data,int p,Vector3 v)
    {
        for (int i=0;i<3;i++) BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(p+i*4),v[i]);
    }

    private static ModelBox? Measure(Geoset mesh,Dictionary<int,Matrix4x4>? pose)
    {
        var points = mesh.Positions.Span;
        if (points.IsEmpty) return null;
        Vector3 min=new(float.MaxValue),max=new(float.MinValue);
        for (int i=0;i<points.Length;i++)
        {
            var v=pose==null ? points[i] : mesh.Deform(i,points[i],pose);
            min=Vector3.Min(min,v);
            max=Vector3.Max(max,v);
        }
        var result=new ModelBox(min,max);
        if (!result.Valid) throw new InvalidDataException("Mesh bounds exceed the preview range.");
        return result;
    }

    public BoundsReport DiagnoseBounds()
    {
        var bytes=Rebuild();
        using var stream=new MemoryStream(bytes,false);
        var index=MdxIndex.Read(stream);
        return ScanBounds(bytes,index,MdxGeometry.Read(stream,index),false);
    }

    // Work on the rebuilt layout so topology edits and reordered clips use current offsets.
    private static BoundsReport ScanBounds(byte[] bytes,MdxIndex index,IReadOnlyList<Geoset> meshes,bool write)
    {
        List<string> findings=[];
        void Note(string message) { if (findings.Count<32) findings.Add(message); }
        var targets=new Dictionary<int,ModelBox>();
        var originals=new Dictionary<int,ModelBox>();
        var flagged=new HashSet<int>();
        ModelBox? stored=null,rest=null,observed=null;
        int model=-1;
        var models=index.Chunks.Where(c=>c.Tag=="MODL").ToArray();
        if (models.Length==1 && models[0].Size is 372 or 376)
        {
            model=(int)(models[0].DataOffset+models[0].Size)-32;
            if (models[0].Size==376) Note("Legacy 376-byte MODL · layout retained");
        }
        else Note("Missing or unsupported MODL");
        void Check(int pos,ModelBox box,string label)
        {
            if (pos<0 || flagged.Contains(pos)) return;
            if (!originals.TryGetValue(pos,out var original))
            {
                original=new(ReadPoint(bytes,pos+4),ReadPoint(bytes,pos+16));
                float radius=BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(pos));
                if (!original.Valid || !float.IsFinite(radius) || radius<0)
                {
                    Note($"{label} · invalid bounds, skipped");
                    flagged.Add(pos);
                    return;
                }
                originals[pos]=original;
                if (pos==model) stored=original;
            }
            var expanded=targets.GetValueOrDefault(pos,original).Include(box);
            if (expanded==original) return;
            if (!targets.ContainsKey(pos))
            {
                string axes="";
                for (int i=0;i<3;i++)
                    if (expanded.Min[i]<original.Min[i] || expanded.Max[i]>original.Max[i]) axes+="XYZ"[i];
                Note($"{label} · outside {axes}");
            }
            targets[pos]=expanded;
        }
        int[] offsets=new int[meshes.Count];
        for (int i=0;i<meshes.Count;i++)
        {
            var mesh=meshes[i];
            int pos=(int)mesh.PositionOffset+mesh.MaterialOffset+(index.Version>800?84:0);
            offsets[i]=pos;
            if (Measure(mesh,null) is not { } box) continue;
            rest=rest?.Include(box) ?? box;
            Check(model,box,$"Model · G{i} rest");
            Check(pos,box,$"G{i} rest");
        }
        observed=rest;
        int samples=0,checkedClips=0,total=0;
        var sequences=index.Chunks.Where(c=>c.Tag=="SEQS").ToArray();
        if (sequences.Length==1 && sequences[0].Size%132==0 && rest!=null)
        {
            total=(int)sequences[0].Size/132;
            using var stream=new MemoryStream(bytes,false);
            MdxMotion? rig=null;
            try { rig=MdxMotion.Read(stream,index); }
            catch (InvalidDataException) { Note("Motion unreadable · rest only"); }
            if (rig!=null && rig.Clips.Count==total && total>0)
            {
                long cost=meshes.Sum(m=>(long)m.Positions.Length+1)+rig.Nodes.Count*8L;
                int capacity=(int)Math.Min(1024,4_000_000/Math.Max(1,cost));
                int steps=Math.Clamp(capacity/total,3,17);
                int[] counts=offsets.Select(p=>BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(p+28))).ToArray();
                if (counts.Any(n=>n!=0 && n!=total)) Note("Mismatched GEOS clip tables skipped");
                for (int c=0;c<total && samples+steps<=capacity;c++)
                {
                    var clip=rig.Clips[c];
                    int seq=(int)sequences[0].DataOffset+c*132+104;
                    long previous=-1;
                    for (int k=0;k<steps;k++)
                    {
                        long ms=(long)(clip.End-clip.Start)*k/(steps-1);
                        if (ms==previous) continue;
                        previous=ms;
                        var pose=rig.Pose(c,ms,false);
                        samples++;
                        for (int i=0;i<meshes.Count;i++)
                        {
                            if (Measure(meshes[i],pose) is not { } box) continue;
                            observed=observed?.Include(box) ?? box;
                            string where=$"G{i} · clip {c} +{ms} ms";
                            Check(model,box,"Model · "+where);
                            Check(offsets[i],box,where);
                            Check(seq,box,"SEQS · "+where);
                            if (counts[i]==total) Check(offsets[i]+32+c*28,box,"GEOS · "+where);
                        }
                    }
                    checkedClips++;
                }
                if (checkedClips<total) Note("Sample limit reached · partial scan");
            }
        }
        else if (sequences.Length>0) Note("Clip scan unavailable");
        if (write) foreach (var (pos,box) in targets)
        {
            var radius=BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(pos));
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(pos),Math.Max(radius,box.Radius));
            PutPoint(bytes,pos+4,box.Min);
            PutPoint(bytes,pos+16,box.Max);
        }
        return new(stored,rest,observed,samples,checkedClips,total,targets.Count,findings);
    }
}
