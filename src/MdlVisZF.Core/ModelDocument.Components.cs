using System.Buffers.Binary;
using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    internal sealed record SurfaceCopy(uint Version,byte[] Material,int[] Fields,int[] Ids,byte[][] Textures);
    private readonly List<SurfaceCopy> _surfaces=[];
    public int ImportedMaterials => _surfaces.Count;
    private int TextureCount => checked((int)_index.Chunks.Where(c=>c.Tag=="TEXS").Sum(c=>(long)c.Size/268))
        + _surfaces.Sum(s=>s.Textures.Length);

    private SurfaceCopy? StaticSurface(uint material)
    {
        if (!_index.SupportsMeshLayout) return null;
        int Int(int at)=>BinaryPrimitives.ReadInt32LittleEndian(_source.AsSpan(at));
        foreach (var chunk in _index.Chunks.Where(c=>c.Tag=="MTLS"))
        {
            int end=(int)(chunk.DataOffset+chunk.Size);
            for (int start=(int)chunk.DataOffset;start<end;)
            {
                if (end-start<20 || Int(start)<20 || Int(start)>end-start) return null;
                int next=start+Int(start);
                if (material!=0) { material--; start=next; continue; }
                int at=start+(_index.Version is 900 or 1000 ? 100 : 20);
                if (at>next || !_source.AsSpan(at-8,4).SequenceEqual("LAYS"u8)) return null;
                int layers=Int(at-4);
                if (layers is <1 or >256) return null;
                List<int> fields=[];
                for (int i=0;i<layers;i++)
                {
                    int length=_index.Version switch { 800=>28,900=>32,1000=>52,_=>60 };
                    if (next-at<length || Int(at+16)!=-1 || Int(at+20)!=0) return null;
                    if (Int(at+12)!=-1) fields.Add(at+12-start);
                    if (_index.Version>=1100)
                    {
                        int slots=Int(at+56);
                        if (slots is <0 or >64) return null;
                        for (int j=0;j<slots;j++) fields.Add(at+60+j*8-start);
                        length+=slots*8;
                    }
                    if (Int(at)!=length || length>next-at) return null;
                    at+=length;
                }
                if (at!=next || fields.Count==0) return null;
                var ids=fields.Select(f=>Int(start+f)).Distinct().ToArray();
                if (ids.Length>256 || ids.Any(i=>i<0)) return null;
                var textures=new List<byte[]>();
                int count=0;
                var ranges=new List<(int Start,int End,int Offset)>();
                foreach (var t in _index.Chunks.Where(c=>c.Tag=="TEXS"))
                {
                    if (t.Size%268!=0) return null;
                    int limit=count+(int)t.Size/268;
                    ranges.Add((count,limit,(int)t.DataOffset));
                    count=limit;
                }
                foreach (int id in ids)
                {
                    var t=ranges.Find(t=>id>=t.Start && id<t.End);
                    if (t.End==0) return null;
                    textures.Add(_source.AsSpan(t.Offset+268*(id-t.Start),268).ToArray());
                }
                return new(_index.Version,_source[start..next],fields.ToArray(),ids,textures.ToArray());
            }
        }
        return material<_surfaces.Count ? _surfaces[(int)material] : null;
    }

    public int PasteComponent(MeshCopy copy,int? bone=null)
    {
        var src=copy.Surface ?? throw new InvalidOperationException("Choose a mesh with static UV0 layers.");
        if (src.Version!=_index.Version && Math.Min(src.Version,_index.Version)<1100)
            throw new InvalidOperationException("Material layouts differ. Use Paste mesh instead.");
        if (copy.Data.Indices.IsEmpty) throw new InvalidOperationException("Select complete faces.");
        var mesh=copy.Data;
        if (bone is int id)
        {
            var joint=Bones().FirstOrDefault(n=>n.Id==id) ?? throw new InvalidOperationException("Choose a target bone.");
            var points=mesh.Positions.ToArray();
            var delta=joint.Pivot-GeometryTransform.Center(mesh,null);
            for (int i=0;i<points.Length;i++) points[i]+=delta;
            mesh=Rigid(mesh with { Positions=points },id);
        }
        using var input=new MemoryStream(_source,false);
        var assets=ModelAssets.Read(input,_index);
        int first=TextureCount,material=assets.MaterialCount+_surfaces.Count;
        if (assets.Warning!=null || material>=16384 || first+src.Ids.Length>16384 ||
            assets.Uses.Count+_surfaces.Sum(s=>s.Fields.Length)+src.Fields.Length>65536)
            throw new InvalidOperationException("Target material table unavailable or full.");
        byte[] data=src.Material.ToArray();
        foreach (int field in src.Fields)
        {
            var value=data.AsSpan(field,4);
            int index=Array.IndexOf(src.Ids,BinaryPrimitives.ReadInt32LittleEndian(value));
            if (index<0) throw new InvalidDataException("Missing texture reference.");
            BinaryPrimitives.WriteInt32LittleEndian(value,first+index);
        }
        var surface=src with { Material=data,Ids=Enumerable.Range(first,src.Ids.Length).ToArray() };
        _surfaces.Add(surface);
        try { return AppendGeometry(mesh with { MaterialId=(uint)material },surface); }
        catch { _surfaces.RemoveAt(_surfaces.Count-1); throw; }
    }
}
