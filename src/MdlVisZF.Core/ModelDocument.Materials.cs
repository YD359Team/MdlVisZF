using System.Buffers.Binary;
using System.Text;

namespace MdlVisZF.Core;

public enum LayerFilter { None, Transparent, Blend, Additive, AddAlpha, Modulate, Modulate2X }

public sealed record MaterialLayer(TextureEntry Texture,LayerFilter Filter=LayerFilter.None,
    uint Shading=0,float Opacity=1,int SourceId=-1);

public sealed partial class ModelDocument
{
    // Only expose layers that the editor can reproduce without dropping shader or animation data.
    public MaterialLayer[] ReadLayers(uint id)
    {
        var src=StaticSurface(id);
        if (src==null) return [];
        var data=src.Material;
        int Int(int p)=>BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p));
        int pos=_index.Version is 900 or 1000 ? 100 : 20;
        if (Int(4)!=0 || Int(8)!=0 || pos==100 && data[12]!=0) return [];
        int count=Int(pos-4);
        List<MaterialLayer> result=[];
        for (int i=0;i<count;i++)
        {
            if (_index.Version>=900 && Int(pos+28)!=BitConverter.SingleToInt32Bits(1)) return [];
            if (_index.Version>=1000 && data.AsSpan(pos+32,20).IndexOfAnyExcept((byte)0)>=0) return [];
            if (_index.Version>=1100 && (Int(pos+52)!=0 || Int(pos+56)!=1 || Int(pos+64)!=0)) return [];
            int texture=Int(pos+(_index.Version>=1100 ? 60 : 12));
            int index=Array.IndexOf(src.Ids,texture);
            if (index<0 || Int(pos+4) is <0 or >6) return [];
            var t=src.Textures[index];
            var path=Encoding.UTF8.GetString(t,4,260).Split('\0')[0];
            result.Add(new(new(BinaryPrimitives.ReadUInt32LittleEndian(t),path,
                BinaryPrimitives.ReadUInt32LittleEndian(t.AsSpan(264))),
                (LayerFilter)Int(pos+4),(uint)Int(pos+8),BitConverter.Int32BitsToSingle(Int(pos+24)),texture));
            pos+=Int(pos);
        }
        return result.ToArray();
    }

    private SurfaceCopy BuildSurface(IReadOnlyList<MaterialLayer> layers,int first)
    {
        if (layers.Count is <1 or >256) throw new InvalidOperationException("Use 1–256 layers.");
        using var buffer=new MemoryStream();
        using var w=new BinaryWriter(buffer);
        w.Write(new byte[12]);
        if (_index.Version is 900 or 1000) w.Write(new byte[80]);
        w.Write("LAYS"u8); w.Write(layers.Count);
        List<byte[]> textures=[];
        List<int> fields=[];
        foreach (var layer in layers)
        {
            if (!Enum.IsDefined(layer.Filter) || !float.IsFinite(layer.Opacity) || layer.Opacity is <0 or >1)
                throw new InvalidDataException("Invalid filter or opacity.");
            var t=layer.Texture;
            var path=t.Path.Replace('/','\\');
            if (Encoding.UTF8.GetByteCount(path)>259 || path.Any(char.IsControl) ||
                path.Contains(':') || path.Length!=0 && path.Split('\\').Any(s=>s.Trim()!=s || s is "" or "." or "..") ||
                t.ReplaceableId==0 && path.Length==0)
                throw new InvalidDataException("Use a relative texture path of 1–259 UTF-8 bytes.");
            var texture=new byte[268];
            BinaryPrimitives.WriteUInt32LittleEndian(texture,t.ReplaceableId);
            Encoding.UTF8.GetBytes(path,texture.AsSpan(4,260));
            BinaryPrimitives.WriteUInt32LittleEndian(texture.AsSpan(264),t.Flags);
            int id=first+textures.Count;
            textures.Add(texture);
            int pos=(int)buffer.Position;
            fields.Add(pos+(_index.Version>=1100 ? 60 : 12));
            w.Write(_index.Version switch { 800=>28,900=>32,1000=>52,_=>68 });
            w.Write((int)layer.Filter); w.Write(layer.Shading);
            w.Write(_index.Version>=1100 ? -1 : id); w.Write(-1); w.Write(0); w.Write(layer.Opacity);
            if (_index.Version>=900) w.Write(1f);
            if (_index.Version>=1000) w.Write(new byte[20]);
            if (_index.Version>=1100) { w.Write(0); w.Write(1); w.Write(id); w.Write(0); }
        }
        buffer.Position=0; w.Write((int)buffer.Length);
        return new(_index.Version,buffer.ToArray(),fields.ToArray(),Enumerable.Range(first,layers.Count).ToArray(),textures.ToArray());
    }

    public uint CreateMaterial(int meshId,IReadOnlyList<MaterialLayer> layers)
    {
        var old=Meshes[meshId];
        using var input=new MemoryStream(_source,false);
        var assets=ModelAssets.Read(input,_index);
        int first=TextureCount,material=assets.MaterialCount+_surfaces.Count;
        if (!_index.SupportsMeshLayout || assets.Warning!=null || material>=16384 || first+layers.Count>16384 ||
            assets.Uses.Count+_surfaces.Sum(s=>s.Fields.Length)+layers.Count>65536)
            throw new InvalidOperationException("Target material table unavailable or full.");
        var surface=BuildSurface(layers,first);
        var next=old with { MaterialId=(uint)material };
        var offset=Offset(old);
        _surfaces.Add(surface);
        try { Rebuild(meshId,next); }
        catch { _surfaces.RemoveAt(_surfaces.Count-1); throw; }
        Remember(new Change(meshId,new(old,offset),new(next,offset),256L+surface.Material.Length+layers.Count*300L,Surface:surface));
        Set(meshId,new(next,offset));
        return (uint)material;
    }
}
