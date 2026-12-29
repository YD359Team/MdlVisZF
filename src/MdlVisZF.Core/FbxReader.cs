using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

// Binary FBX. Skip unrelated subtrees (including unrequested media) by absolute offset.
internal static partial class FbxReader
{
    private sealed record Node(string Tag,object[] Values,List<Node> Children)
    {
        public Node? Get(string tag) => Children.Find(n=>n.Tag==tag);
        public object? At(int i) => (uint)i<Values.Length ? Values[i] : null;
        public long Id => Convert.ToInt64(At(0));
        public T ArrayOf<T>(string key) => Get(key)?.At(0) is T data ? data : throw Bad(key);
        public object[]? Property(string key) => Get("Properties70")?.Children.Find(n=>n.At(0) as string==key)?.Values;
    }

    private static InvalidDataException Bad(string field) => new($"Invalid or unsupported FBX {field}.");

    private static Node Parse(Stream stream,bool rigged,bool animated,bool media,bool clipsOnly)
    {
        if (stream.Length is <27 or >ModelDocument.MaxEditBytes) throw Bad("size (64 MiB limit)");
        using var r = new BinaryReader(stream,Encoding.UTF8,true);
        if (!r.ReadBytes(23).AsSpan().SequenceEqual(ModelDocument.FbxHeader))
            throw Bad("header. Choose binary FBX 7.x");
        int version=r.ReadInt32();
        if (version is <7000 or >=8000) throw Bad("version");
        long Word() => version>=7500 ? r.ReadInt64() : r.ReadUInt32();
        int nodes=0, budget=80*1024*1024;
        int Size(long end)
        {
            int length=r.ReadInt32();
            if (length<0 || length>end-stream.Position) throw Bad("property size");
            return length;
        }
        object Value(long end)
        {
            char type=(char)r.ReadByte();
            switch (type)
            {
                case 'C': case 'B': return r.ReadByte();
                case 'Y': return r.ReadInt16();
                case 'I': return r.ReadInt32();
                case 'L': return r.ReadInt64();
                case 'F': return r.ReadSingle();
                case 'D': return r.ReadDouble();
                case 'S':
                    int size=Size(end);
                    if (size>65536) throw Bad("string");
                    return Encoding.UTF8.GetString(r.ReadBytes(size));
                case 'R': int skip=Size(end); if (media) return r.ReadBytes(skip); stream.Position+=skip; return 0;
                case 'i': case 'd': case 'f': case 'l':
                    int count=r.ReadInt32(), encoding=r.ReadInt32(), length=Size(end);
                    int stride=type is 'd' or 'l'?8:4;
                    if (count<0 || count>9_000_000 || (budget-=count*(type=='i'?4:8))<0 ||
                        encoding is not (0 or 1) || encoding==0 && length!=stride*count) throw Bad("array");
                    using (var raw=new MemoryStream(r.ReadBytes(length),false))
                    using (var data=new BinaryReader(encoding==1 ? new ZLibStream(raw,CompressionMode.Decompress) : raw))
                    {
                        if (type=='l')
                        {
                            var times=new long[count];
                            for (int i=0;i<count;i++) times[i]=data.ReadInt64();
                            return times;
                        }
                        if (type=='i')
                        {
                            var ints=new int[count];
                            for (int i=0;i<count;i++) ints[i]=data.ReadInt32();
                            return ints;
                        }
                        var numbers=new double[count];
                        for (int i=0;i<count;i++) numbers[i]=type=='d'?data.ReadDouble():data.ReadSingle();
                        return numbers;
                    }
                default: throw Bad("property type");
            }
        }
        List<Node> Children(long limit,int depth)
        {
            if (depth>16) throw Bad("depth");
            List<Node> result=[];
            while (stream.Position<limit)
            {
                long end=Word(), count=Word(), bytes=Word();
                int len=r.ReadByte();
                if (end==0) break;
                if (++nodes>150000 || end>limit || end<stream.Position+len) throw Bad("node bounds");
                string tag=Encoding.ASCII.GetString(r.ReadBytes(len));
                if (clipsOnly && tag is "Geometry" or "Deformer")
                {
                    stream.Position=end;
                    continue;
                }
                if (tag is not ("Objects" or "Geometry" or "Model" or "Connections" or "C" or
                    "GlobalSettings" or "Properties70" or "P" or "Vertices" or "PolygonVertexIndex" or
                    "LayerElementNormal" or "LayerElementUV" or "MappingInformationType" or
                    "ReferenceInformationType" or "UV" or "UVIndex" or "Normals" or "NormalsIndex") &&
                    !(media && tag is "Material" or "Texture" or "Video" or "Content") &&
                    !(rigged && tag is "Pose" or "PoseNode" or "Node" or "Matrix" or "Deformer" or "Indexes" or "Weights" or "TransformLink") &&
                    !(animated && tag is "AnimationStack" or "AnimationLayer" or "AnimationCurveNode" or
                        "AnimationCurve" or "KeyTime" or "KeyValueFloat"))
                {
                    stream.Position=end;
                    continue;
                }
                if (count is <0 or >64 || bytes<0 || bytes>end-stream.Position) throw Bad("properties");
                long dataEnd=stream.Position+bytes;
                var values=new object[count];
                for (int i=0;i<count;i++) values[i]=Value(dataEnd);
                if (stream.Position!=dataEnd) throw Bad("property length");
                var children=Children(end,depth+1);
                if (stream.Position!=end) throw Bad("node length");
                result.Add(new(tag,values,children));
            }
            return result;
        }
        return new("",[],Children(stream.Length,0));
    }

    private static Matrix4x4 Local(Node model,Func<string,Vector3,Vector3>? sample=null)
    {
        Vector3 V(string key, Vector3 fallback=default) => model.Property(key) is {Length:>=7} p
            ? new(Convert.ToSingle(p[4]),Convert.ToSingle(p[5]),Convert.ToSingle(p[6])) : fallback;
        if (Convert.ToInt32(model.Property("RotationOrder")?.ElementAtOrDefault(4))!=0 ||
            V("PreRotation")!=default || V("PostRotation")!=default || V("RotationPivot")!=default ||
            V("ScalingPivot")!=default || V("GeometricRotation")!=default || V("GeometricTranslation")!=default ||
            V("GeometricScaling",Vector3.One)!=Vector3.One || V("RotationOffset")!=default || V("ScalingOffset")!=default)
            throw Bad("transform. Apply transforms before exporting");
        Vector3 Channel(string key,Vector3 fallback=default)
        {
            var value=V(key,fallback);
            return sample==null ? value : sample(key,value);
        }
        Vector3 rot=Channel("Lcl Rotation")*(MathF.PI/180);
        return Matrix4x4.CreateScale(Channel("Lcl Scaling",Vector3.One))*Matrix4x4.CreateRotationX(rot.X)*
            Matrix4x4.CreateRotationY(rot.Y)*Matrix4x4.CreateRotationZ(rot.Z)*Matrix4x4.CreateTranslation(Channel("Lcl Translation"));
    }

    // One material per mesh. Never resolve external filenames from an FBX.
    private static Dictionary<long,uint> EmbeddedMaps(List<Node> objects,List<Node> connections,List<PreviewTexture> media)
    {
        var nodes=objects.Where(o=>o.Tag is "Material" or "Texture" or "Video" or "Model").ToDictionary(o=>o.Id);
        var children=connections.Where(c=>c.Tag=="C" && c.At(0) as string=="OO")
            .ToLookup(c=>Convert.ToInt64(c.At(2)),c=>Convert.ToInt64(c.At(1)));
        var diffuse=connections.Where(c=>c.Tag=="C" && c.At(0) as string=="OP" &&
            c.At(3) as string is "DiffuseColor" or "Diffuse")
            .ToLookup(c=>Convert.ToInt64(c.At(2)),c=>Convert.ToInt64(c.At(1)));
        var videos=new Dictionary<long,uint>();
        var result=new Dictionary<long,uint>();
        long remaining=ModelDocument.MaxEditBytes;
        var textures=nodes.Values.Where(n=>n.Tag=="Texture").ToDictionary(n=>n.Id,
            n=>children[n.Id].FirstOrDefault(id=>nodes.GetValueOrDefault(id)?.Tag=="Video"));
        var maps=nodes.Values.Where(n=>n.Tag=="Material").ToDictionary(n=>n.Id,
            n=>textures.GetValueOrDefault(diffuse[n.Id].FirstOrDefault(textures.ContainsKey)));
        foreach (var model in nodes.Values.Where(n=>n.Tag=="Model"))
        {
            var slots=children[model.Id].Where(maps.ContainsKey).Take(2).ToArray();
            if (slots.Length!=1) continue;
            long video=maps[slots[0]];
            if (video==0 || nodes[video].Get("Content")?.At(0) is not byte[] {Length:>0} bytes) continue;
            if (!videos.TryGetValue(video,out uint slot))
            {
                if (media.Count>=256 || remaining<=0) throw Bad("embedded texture budget");
                try
                {
                    var image=PreviewTexture.Read(new MemoryStream(bytes,false),Math.Min(remaining,16777216));
                    remaining-=image.Pixels.Length;
                    media.Add(image);
                    slot=(uint)media.Count;
                }
                catch (InvalidDataException) { slot=0; }
                videos.Add(video,slot);
            }
            if (slot!=0) result.Add(model.Id,slot);
        }
        return result;
    }

    internal static IEnumerable<Geoset> Read(Stream stream,List<RigNode>? joints=null,Animation? animation=null,List<PreviewTexture>? media=null,bool clipsOnly=false)
    {
        var root=Parse(stream,joints!=null,animation!=null,media!=null,clipsOnly);
        var objects=root.Get("Objects")?.Children ?? throw Bad("objects");
        var settings=root.Get("GlobalSettings");
        double Number(string key,double fallback) => settings?.Property(key) is {Length:>=5} p ? Convert.ToDouble(p[4]) : fallback;
        float scale=(float)(Number("UnitScaleFactor",100)/100);
        if (!(scale>0) || !float.IsFinite(scale) || Number("UpAxisSign",1)!=1 || Number("CoordAxis",0)!=0 ||
            Number("CoordAxisSign",1)!=1) throw Bad("axes or units");
        var basis=Number("UpAxis",1) switch
        {
            1 => new Matrix4x4(1,0,0,0, 0,0,1,0, 0,-1,0,0, 0,0,0,1),
            2 => Matrix4x4.Identity,
            _ => throw Bad("up axis")
        };
        if (Number("UpAxis",1)==1 && (Number("FrontAxis",2)!=2 || Number("FrontAxisSign",1)!=1) ||
            Number("UpAxis",1)==2 && (Number("FrontAxis",1)!=1 || Number("FrontAxisSign",-1)!=-1))
            throw Bad("axis convention. Use Blender -Z forward / Y up");
        var models=objects.Where(n=>n.Tag=="Model").ToDictionary(n=>n.Id);
        var links=(root.Get("Connections")?.Children ?? []).Where(c=>c.Tag=="C" && c.At(0) as string=="OO")
            .ToLookup(c=>Convert.ToInt64(c.At(1)),c=>Convert.ToInt64(c.At(2)));
        var materials=media==null ? null : EmbeddedMaps(objects,root.Get("Connections")?.Children ?? [],media);
        var conversion=basis*Matrix4x4.CreateScale(scale);
        var rig=joints==null ? null : new Skeleton(objects,links,conversion,joints,clipsOnly);
        if (animation!=null) rig!.ImportClips(animation,objects,root.Get("Connections")?.Children ?? throw Bad("connections"),models,links,conversion,joints!);
        if (clipsOnly) yield break;
        int meshes=0,vertices=0,indices=0,corners=0;
        foreach (var geo in objects.Where(n=>n.Tag=="Geometry" && n.At(2) as string=="Mesh"))
        foreach (long instance in links[geo.Id].Where(models.ContainsKey).DefaultIfEmpty())
        {
            if (++meshes>4096 || (corners+=geo.ArrayOf<int[]>("PolygonVertexIndex").Length)>3_000_000)
                throw Bad("mesh budget");
            Matrix4x4 transform=Matrix4x4.Identity;
            int depth=0;
            if (rig==null || !rig.Bind(instance,out transform))
            {
                transform=Matrix4x4.Identity;
                for (long id=instance;id!=0 && models.TryGetValue(id,out var model);id=links[id].FirstOrDefault(models.ContainsKey))
                {
                    if (++depth>128) throw Bad("model hierarchy");
                    transform*=Local(model);
                }
            }
            List<int>? sources=rig==null ? null : [];
            var mesh=Geometry(geo,transform*conversion,sources);
            if (rig!=null) mesh=rig.Apply(geo,mesh,sources!);
            if ((vertices+=mesh.Positions.Length)>1_000_000 || (indices+=mesh.Indices.Length)>3_000_000)
                throw Bad("geometry budget");
            if (materials!=null && materials.TryGetValue(instance,out uint material))
                mesh=mesh with { MaterialId=material };
            yield return mesh;
        }
    }

    private sealed class Attribute(Node? layer,string key,int stride)
    {
        private readonly double[] _values=layer?.ArrayOf<double[]>(key) ?? [];
        private readonly int[]? _indices=layer?.Get(key+"Index")?.At(0) as int[];
        private readonly string? _mapping=layer?.Get("MappingInformationType")?.At(0) as string;
        public Vector3 Get(int point,int corner,int polygon)
        {
            if (layer==null) return default;
            int i=_mapping switch
            {
                "ByPolygonVertex"=>corner, "ByVertice" or "ByVertex"=>point,
                "ByPolygon"=>polygon, "AllSame"=>0, _=>throw Bad("attribute mapping")
            };
            if (_indices!=null) i=i<_indices.Length ? _indices[i] : throw Bad("attribute index");
            if ((uint)i>=_values.Length/stride) throw Bad("attribute range");
            i*=stride;
            return new((float)_values[i],(float)_values[i+1],stride==3?(float)_values[i+2]:0);
        }
    }

    private static Geoset Geometry(Node geo,Matrix4x4 matrix,List<int>? sources)
    {
        if (!Matrix4x4.Invert(matrix,out var inverse)) throw Bad("singular transform");
        var normalMatrix=Matrix4x4.Transpose(inverse);
        bool flip=matrix.GetDeterminant()<0;
        var points=geo.ArrayOf<double[]>("Vertices");
        var faces=geo.ArrayOf<int[]>("PolygonVertexIndex");
        var tex=new Attribute(geo.Get("LayerElementUV"),"UV",2);
        var normals=new Attribute(geo.Get("LayerElementNormal"),"Normals",3);
        List<Vector3> positions=[],directions=[];
        List<Vector2> uv=[];
        List<ushort> triangles=[];
        Dictionary<(int,Vector2,Vector3),ushort> map=[];
        int first=0,polygon=0;
        Vector3 Point(int corner)
        {
            int v=faces[corner];
            if (v<0) v=~v;
            if (v>=points.Length/3) throw Bad("vertex index");
            return Vector3.Transform(new Vector3((float)points[v*3],(float)points[v*3+1],(float)points[v*3+2]),matrix);
        }
        ushort Vertex(int c,Vector3 face)
        {
            int v=faces[c]<0 ? ~faces[c] : faces[c];
            var pos=Point(c);
            var t=tex.Get(v,c,polygon);
            Vector2 st=new(t.X,1-t.Y);
            var n=Vector3.TransformNormal(normals.Get(v,c,polygon),normalMatrix);
            n=n==default ? face : Vector3.Normalize(n);
            if (!float.IsFinite(pos.LengthSquared()+st.LengthSquared()+n.LengthSquared())) throw Bad("non-finite coordinates");
            if (map.TryGetValue((v,st,n),out ushort existing)) return existing;
            if (positions.Count>=65536) throw Bad("mesh over 65,536 vertices. Split the mesh first");
            ushort index=(ushort)positions.Count;
            map.Add((v,st,n),index);
            sources?.Add(v);
            positions.Add(pos); directions.Add(n); uv.Add(st);
            return index;
        }
        for (int end=0;end<faces.Length;end++)
        {
            if (faces[end]>=0) continue;
            if (end-first<2) throw Bad("polygon");
            for (int i=first+1;i<end;i++)
            {
                int b=flip?i+1:i,c=flip?i:i+1;
                var cross=Vector3.Cross(Point(b)-Point(first),Point(c)-Point(first));
                var face=cross==default ? Vector3.UnitZ : Vector3.Normalize(cross);
                triangles.Add(Vertex(first,face)); triangles.Add(Vertex(b,face)); triangles.Add(Vertex(c,face));
                if (triangles.Count>3_000_000) throw Bad("triangle count");
            }
            polygon++;
            first=end+1;
        }
        if (first!=faces.Length || triangles.Count==0) throw Bad("polygon stream");
        return new(positions.ToArray(),triangles.ToArray(),0,-1)
        {
            GeneratedNormals=directions.ToArray(), UV=uv.ToArray(), Groups=new byte[positions.Count],
            Matrices=[[0]], PrimitiveCounts=[triangles.Count]
        };
    }
}
