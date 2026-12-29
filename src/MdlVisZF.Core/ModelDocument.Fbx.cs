using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    internal static ReadOnlySpan<byte> FbxHeader => "Kaydara FBX Binary  \0\x1a\0"u8;

    public static MdxMotion ReadFbxClips(Stream input)
    {
        List<RigNode> joints=[];
        var animation=new FbxReader.Animation();
        // Enumerate the reader for its skeleton and clip data only.
        foreach (var _ in FbxReader.Read(input,joints,animation,clipsOnly:true)) { }
        using var file=new MemoryStream(StarterModel.Rig(joints,animation),false);
        var motion=MdxMotion.Read(file,MdxIndex.Read(file));
        if (motion.Nodes.Count!=joints.Count || motion.Clips.Count!=animation.Clips.Count)
            throw new InvalidDataException("Incomplete FBX animation.");
        return motion;
    }

    public static byte[] FromFbx(Stream input)
    {
        return ImportFbx(input,null);
    }

    public static byte[] FromRiggedFbx(Stream input) => ImportFbx(input,[]);

    public static byte[] FromAnimatedFbx(Stream input) => ImportFbx(input,[],new FbxReader.Animation());

    public static byte[] FromFbx(Stream input,Dictionary<int,PreviewTexture> images) => ImportFbx(input,null,null,images);
    public static byte[] FromRiggedFbx(Stream input,Dictionary<int,PreviewTexture> images) => ImportFbx(input,[],null,images);
    public static byte[] FromAnimatedFbx(Stream input,Dictionary<int,PreviewTexture> images) => ImportFbx(input,[],new(),images);

    private static byte[] ImportFbx(Stream input,List<RigNode>? joints,FbxReader.Animation? animation=null,
        Dictionary<int,PreviewTexture>? images=null)
    {
        List<PreviewTexture>? embedded=images==null ? null : [];
        var meshes=FbxReader.Read(input,joints,animation,embedded).ToList();
        var doc=new ModelDocument(new MemoryStream(joints==null ? StarterModel.Empty() : StarterModel.Rig(joints,animation)));
        if (joints!=null && doc.Motion.Nodes.Count!=joints.Count) throw new InvalidDataException("Invalid rig.");
        // Starter MDX reserves M0/T0 for meshes without an embedded diffuse map.
        for (int i=1;i<=embedded?.Count;i++)
            doc._surfaces.Add(doc.BuildSurface([new(new(0,$"Textures\\Texture-T{i}.blp",0))],i));
        foreach (var mesh in meshes)
        {
            doc._original.Add(mesh);
            doc._current.Add(mesh);
        }
        if (doc.Meshes.Count == 0) throw new InvalidDataException("No polygon meshes in this FBX.");
        doc.SetExpandOnExport(true);
        var result=doc.ExportGeometry();
        if (images!=null && embedded!=null)
        {
            images.Clear();
            for (int i=0;i<embedded.Count;i++) images.Add(i+1,embedded[i]);
        }
        return result;
    }

    public byte[] ExportFbx() => WriteFbx(false);
    public byte[] ExportRiggedFbx() => WriteFbx(true);

    public byte[] ExportAnimatedFbx() => WriteFbx(true,true);

    public byte[] ExportFbx(IReadOnlyDictionary<int,PreviewTexture>? images) => WriteFbx(false,false,images);
    public byte[] ExportRiggedFbx(IReadOnlyDictionary<int,PreviewTexture>? images) => WriteFbx(true,false,images);
    public byte[] ExportAnimatedFbx(IReadOnlyDictionary<int,PreviewTexture>? images) => WriteFbx(true,true,images);

    private byte[] WriteFbx(bool rigged,bool animated=false,IReadOnlyDictionary<int,PreviewTexture>? images=null)
    {
        using var output = new MemoryStream();
        using var w = new BinaryWriter(output);
        w.Write(FbxHeader);
        w.Write(7400);
        byte[] zero = new byte[13];
        void Text(string s)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(s);
            w.Write((byte)'S'); w.Write(bytes.Length); w.Write(bytes);
        }
        void Node(string tag, Action? children, params object[] values)
        {
            long start = output.Position;
            w.Write(0); w.Write(values.Length); w.Write(0);
            w.Write((byte)tag.Length); w.Write(Encoding.ASCII.GetBytes(tag));
            long data = output.Position;
            foreach (var value in values)
                switch (value)
                {
                    case string s: Text(s); break;
                    case long l: w.Write((byte)'L'); w.Write(l); break;
                    case int i: w.Write((byte)'I'); w.Write(i); break;
                    case double d: w.Write((byte)'D'); w.Write(d); break;
                    case byte[] a: w.Write((byte)'R'); w.Write(a.Length); w.Write(a); break;
                    case long[] a:
                        w.Write((byte)'l'); w.Write(a.Length); w.Write(0); w.Write(a.Length*8);
                        foreach (var v in a) w.Write(v);
                        break;
                    case float[] a:
                        w.Write((byte)'f'); w.Write(a.Length); w.Write(0); w.Write(a.Length*4);
                        foreach (var v in a) w.Write(v);
                        break;
                    case double[] a:
                        w.Write((byte)'d'); w.Write(a.Length); w.Write(0); w.Write(a.Length*8);
                        foreach (var v in a) w.Write(v);
                        break;
                    case int[] a:
                        w.Write((byte)'i'); w.Write(a.Length); w.Write(0); w.Write(a.Length*4);
                        foreach (var v in a) w.Write(v);
                        break;
                    default: throw new InvalidOperationException("Unsupported FBX property.");
                }
            int size = checked((int)(output.Position-data));
            if (children != null) { children(); w.Write(zero); }
            long end = output.Position;
            output.Position = start;
            w.Write(checked((int)end));
            output.Position = start+8;
            w.Write(size);
            output.Position = end;
        }
        void Leaf(string tag, params object[] values) => Node(tag,null,values);
        Node("FBXHeaderExtension",()=>{
            Leaf("FBXHeaderVersion",1003); Leaf("FBXVersion",7400); Leaf("Creator","MdlVisZF");
        });
        Node("GlobalSettings",()=>{
            Leaf("Version",1000);
            Node("Properties70",()=>{
                void Axis(string key,int value) => Leaf("P",key,"int","Integer","",value);
                if (animated) Leaf("P","TimeMode","enum","","",6);
                Axis("UpAxis",1); Axis("UpAxisSign",1); Axis("FrontAxis",2);
                Axis("FrontAxisSign",1); Axis("CoordAxis",0); Axis("CoordAxisSign",1);
                Leaf("P","UnitScaleFactor","double","Number","",100d);
                Leaf("P","OriginalUnitScaleFactor","double","Number","",100d);
            });
        });
        var ids = Enumerable.Range(0,Meshes.Count).Where(i=>!Meshes[i].Indices.IsEmpty).ToArray();
        if (ids.Length==0) throw new InvalidOperationException("Add faces before exporting FBX.");
        long budget=60*1024*1024-ids.Sum(i=>Meshes[i].Positions.Length*40L+Meshes[i].Indices.Length*32L+2048);
        static long MaterialKey(int slot)=>7_000_000_000L+3L*slot;
        Dictionary<int,int> slots=[];
        Dictionary<int,byte[]> maps=[];
        if (images is { Count:>0 })
        {
            using var file=new MemoryStream(ExportGeometry(),false);
            var assets=ModelAssets.Read(file,MdxIndex.Read(file));
            foreach (int id in ids)
            {
                int slot=assets.PreviewTextureId(Meshes[id].MaterialId);
                if (slot<0 || !images.TryGetValue(slot,out var image)) continue;
                slots[id]=slot;
                if (maps.ContainsKey(slot)) continue;
                var png=image.ToPng();
                budget-=png.Length+2048;
                if (budget<0) break;
                maps.Add(slot,png);
            }
        }
        if (budget<0)
            throw new InvalidOperationException("FBX exceeds the 64 MiB interchange limit.");
        static void Put(double[] a,int i,Vector3 v)
        {
            a[i*3]=v.X; a[i*3+1]=v.Z; a[i*3+2]=-v.Y;
        }
        Dictionary<int,RigNode> joints=rigged ? Motion.Nodes.ToDictionary(j=>j.Id) : [];
        List<Cluster> groups=rigged ? Clusters(ids,joints,budget) : [];
        const long armature=10;
        List<object[]> actions=[];
        Node("Objects",()=>{
            foreach (var (slot,png) in maps)
            {
                long key=MaterialKey(slot);
                string name=$"T{slot}",file=name+".png";
                Node("Material",()=>{
                    Leaf("Version",102); Leaf("ShadingModel","phong"); Leaf("MultiLayer",0);
                    Node("Properties70",()=>Leaf("P","DiffuseColor","Color","","A",1d,1d,1d));
                },key,name+"\0\u0001Material","");
                Node("Texture",()=>{
                    Leaf("Type","TextureVideoClip"); Leaf("Version",202);
                    Leaf("TextureName",name+"\0\u0001Texture"); Leaf("Media",name+"\0\u0001Video");
                    Leaf("FileName",file); Leaf("RelativeFilename",file);
                    Node("Properties70",()=>Leaf("P","UVSet","KString","","","UVMap"));
                },key+1,name+"\0\u0001Texture","");
                Node("Video",()=>{
                    Leaf("Type","Clip"); Leaf("Filename",file); Leaf("RelativeFilename",file); Leaf("Content",png);
                },key+2,name+"\0\u0001Video","Clip");
            }
            if (animated) WriteActions(Node,actions,joints);
            if (rigged)
            {
                Node("Model",()=>Leaf("Version",232),armature,"Armature\0\u0001Model","Null");
                HashSet<string> names=new(StringComparer.OrdinalIgnoreCase);
                foreach (var joint in joints.Values)
                {
                    long key=JointId(joint.Id);
                    Vector3 p=joint.Pivot-(joints.GetValueOrDefault(joint.Parent)?.Pivot ?? default);
                    string name=string.IsNullOrWhiteSpace(joint.Name) ? $"Bone{joint.Id}" : joint.Name;
                    while (!names.Add(name)) name+=$"_{joint.Id}";
                    Node("Model",()=>{
                        Leaf("Version",232);
                        Node("Properties70",()=>Leaf("P","Lcl Translation","Lcl Translation","","A",(double)p.X,(double)p.Z,-(double)p.Y));
                    },key,name+"\0\u0001Model","LimbNode");
                    Node("NodeAttribute",()=>Leaf("TypeFlags","Skeleton"),key+1,name+"\0\u0001NodeAttribute","LimbNode");
                }
                foreach (int id in ids)
                    Node("Deformer",()=>Leaf("Version",101),SkinId(id),$"Skin{id}\0\u0001Deformer","Skin");
                foreach (var group in groups)
                {
                    Vector3 p=joints[group.Bone].Pivot;
                    Node("Deformer",()=>{
                        Leaf("Version",100);
                        Leaf("Indexes",group.Indices.ToArray());
                        Leaf("Weights",group.Weights.ToArray());
                        Leaf("Transform",PivotMatrix(-p));
                        Leaf("TransformLink",PivotMatrix(p));
                        Leaf("TransformAssociateModel",PivotMatrix(default));
                    },group.Id,$"Cluster{group.Id}\0\u0001SubDeformer","Cluster");
                }
                Node("Pose",()=>{
                    Leaf("Type","BindPose"); Leaf("Version",100); Leaf("NbPoseNodes",1+joints.Count+ids.Length);
                    void Pose(long key,Vector3 p)=>Node("PoseNode",()=>{
                        Leaf("Node",key); Leaf("Matrix",PivotMatrix(p));
                    });
                    Pose(armature,default);
                    foreach (var joint in joints.Values) Pose(JointId(joint.Id),joint.Pivot);
                    foreach (int id in ids) Pose(1001L+2*id,default);
                },11L,"Rest\0\u0001Pose","BindPose");
            }
            foreach (int id in ids)
            {
                long key = 1000L+2*id;
                var m = CopyRest(id,null,null,false).Data;
                Node("Geometry",()=>{
                    var vertices = new double[m.Positions.Length*3];
                    var uv = new double[m.Positions.Length*2];
                    for (int i=0;i<m.Positions.Length;i++)
                    {
                        Put(vertices,i,m.Positions.Span[i]);
                        uv[2*i]=m.UV.Span[i].X; uv[2*i+1]=1d-m.UV.Span[i].Y;
                    }
                    var normals = new double[m.Indices.Length*3];
                    int[] indices = new int[m.Indices.Length], uvIndex = new int[indices.Length];
                    for (int i=0;i<indices.Length;i++)
                    {
                        int v=m.Indices.Span[i];
                        indices[i]=i%3==2 ? ~v : v;
                        uvIndex[i]=v;
                        Put(normals,i,m.GeneratedNormals![v]);
                    }
                    Leaf("Vertices",vertices); Leaf("PolygonVertexIndex",indices); Leaf("GeometryVersion",124);
                    Node("LayerElementNormal",()=>{
                        Leaf("Version",101); Leaf("Name",""); Leaf("MappingInformationType","ByPolygonVertex");
                        Leaf("ReferenceInformationType","Direct"); Leaf("Normals",normals);
                    },0);
                    Node("LayerElementUV",()=>{
                        Leaf("Version",101); Leaf("Name","UVMap"); Leaf("MappingInformationType","ByPolygonVertex");
                        Leaf("ReferenceInformationType","IndexToDirect"); Leaf("UV",uv); Leaf("UVIndex",uvIndex);
                    },0);
                    if (slots.ContainsKey(id)) Node("LayerElementMaterial",()=>{
                        Leaf("Version",101); Leaf("Name",""); Leaf("MappingInformationType","AllSame");
                        Leaf("ReferenceInformationType","IndexToDirect"); Leaf("Materials",new int[]{0});
                    },0);
                    Node("Layer",()=>{
                        if (slots.ContainsKey(id)) Node("LayerElement",()=>{ Leaf("Type","LayerElementMaterial"); Leaf("TypedIndex",0); });
                        Leaf("Version",100);
                        foreach (string layer in new[]{"LayerElementNormal","LayerElementUV"})
                            Node("LayerElement",()=>{ Leaf("Type",layer); Leaf("TypedIndex",0); });
                    },0);
                },key,$"G{id}\0\u0001Geometry","Mesh");
                Node("Model",()=>{
                    Leaf("Version",232);
                    Node("Properties70",()=>Leaf("P","Lcl Scaling","Lcl Scaling","","A",1d,1d,1d));
                    Leaf("Culling","CullingOff");
                },key+1,$"G{id}\0\u0001Model","Mesh");
            }
        });
        Node("Connections",()=>{
            foreach (int slot in maps.Keys)
            {
                long key=MaterialKey(slot);
                Leaf("C","OO",key+2,key+1);
                Leaf("C","OP",key+1,key,"DiffuseColor");
            }
            foreach (var link in actions) Leaf("C",link);
            if (rigged)
            {
                Leaf("C","OO",armature,0L);
                foreach (var joint in joints.Values)
                {
                    long key=JointId(joint.Id);
                    Leaf("C","OO",key,joints.ContainsKey(joint.Parent) ? JointId(joint.Parent) : armature);
                    Leaf("C","OO",key+1,key);
                }
                foreach (int id in ids) Leaf("C","OO",SkinId(id),1000L+2*id);
                foreach (var group in groups)
                {
                    Leaf("C","OO",group.Id,SkinId(group.Mesh));
                    Leaf("C","OO",JointId(group.Bone),group.Id);
                }
            }
            foreach (int id in ids)
            {
                long key=1000L+2*id;
                if (slots.TryGetValue(id,out int slot)) Leaf("C","OO",MaterialKey(slot),key+1);
                Leaf("C","OO",key,key+1); Leaf("C","OO",key+1,0L);
            }
        });
        w.Write(zero);
        w.Write(Convert.FromHexString("FABCAB09D0C8D466B176FB831CF7267E"));
        w.Write(0); w.Write(new byte[16-output.Position%16]); w.Write(7400); w.Write(new byte[120]);
        w.Write(Convert.FromHexString("F85A8C6ADEF5D97EECE90CE3758F290B"));
        if (output.Length>MaxEditBytes) throw new InvalidOperationException("FBX exceeds 64 MiB.");
        return output.ToArray();
    }
}
