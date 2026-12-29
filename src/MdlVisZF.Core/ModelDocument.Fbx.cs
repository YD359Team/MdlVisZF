using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    internal static ReadOnlySpan<byte> FbxHeader => "Kaydara FBX Binary  \0\x1a\0"u8;

    public static byte[] FromFbx(Stream input)
    {
        var doc = new ModelDocument(new MemoryStream(StarterModel.Empty()));
        foreach (var mesh in FbxReader.Read(input))
        {
            doc._original.Add(mesh);
            doc._current.Add(mesh);
        }
        if (doc.Meshes.Count == 0) throw new InvalidDataException("No polygon meshes in this FBX.");
        doc.SetExpandOnExport(true);
        return doc.ExportGeometry();
    }

    public byte[] ExportFbx()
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
                Axis("UpAxis",1); Axis("UpAxisSign",1); Axis("FrontAxis",2);
                Axis("FrontAxisSign",1); Axis("CoordAxis",0); Axis("CoordAxisSign",1);
                Leaf("P","UnitScaleFactor","double","Number","",100d);
                Leaf("P","OriginalUnitScaleFactor","double","Number","",100d);
            });
        });
        var ids = Enumerable.Range(0,Meshes.Count).Where(i=>!Meshes[i].Indices.IsEmpty).ToArray();
        if (ids.Length==0) throw new InvalidOperationException("Add faces before exporting FBX.");
        if (ids.Sum(i=>Meshes[i].Positions.Length*40L+Meshes[i].Indices.Length*32L+2048)>60*1024*1024)
            throw new InvalidOperationException("FBX exceeds the 64 MiB interchange limit.");
        static void Put(double[] a,int i,Vector3 v)
        {
            a[i*3]=v.X; a[i*3+1]=v.Z; a[i*3+2]=-v.Y;
        }
        Node("Objects",()=>{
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
                    Node("Layer",()=>{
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
            foreach (int id in ids)
            {
                long key=1000L+2*id;
                Leaf("C","OO",key,key+1); Leaf("C","OO",key+1,0L);
            }
        });
        w.Write(zero);
        w.Write(Convert.FromHexString("FABCAB09D0C8D466B176FB831CF7267E"));
        w.Write(0); w.Write(new byte[16-output.Position%16]); w.Write(7400); w.Write(new byte[120]);
        w.Write(Convert.FromHexString("F85A8C6ADEF5D97EECE90CE3758F290B"));
        return output.ToArray();
    }
}
