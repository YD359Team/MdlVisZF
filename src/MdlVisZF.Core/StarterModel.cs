using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

/// <summary>A self-contained Classic cube with flat normals, UVs and a two-node rig.</summary>
public static class StarterModel
{
    public static byte[] Cube() => Build(true);
    public static byte[] Empty() => Build(false);

    internal static byte[] Rig(List<RigNode> joints,FbxReader.Animation? animation) => Build(false,joints,animation);

    private static byte[] Build(bool sample,List<RigNode>? joints=null,FbxReader.Animation? animation=null)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer, Encoding.ASCII, true);
        void Header(string tag, int count) { w.Write(Encoding.ASCII.GetBytes(tag)); w.Write(count); }
        void Block(string? tag, Action write)
        {
            if (tag != null) w.Write(Encoding.ASCII.GetBytes(tag));
            long offset = buffer.Position;
            w.Write(0);
            write();
            long end = buffer.Position;
            buffer.Position = offset;
            w.Write((int)(end - offset) - (tag == null ? 0 : 4));
            buffer.Position = end;
        }
        void Name(string value)
        {
            w.Write(Encoding.UTF8.GetBytes(value));
            w.Write(new byte[80 - Encoding.UTF8.GetByteCount(value)]);
        }
        void Point(Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        void Bounds()
        {
            w.Write(48f);
            Point(new(-24, -24, -16));
            Point(new(24, 24, 24));
        }
        w.Write("MDLX"u8);
        Header("VERS", 4); w.Write(joints==null ? 800 : 1100);
        Block("MODL", () => { Name(sample ? "Cube" : "Untitled"); w.Write(new byte[260]); Bounds(); w.Write(150); });
        if (animation!=null) Block("SEQS",()=>{
            foreach (var clip in animation.Clips)
            {
                Name(clip.Name); w.Write(clip.Start); w.Write(clip.End);
                w.Write(0f); w.Write(clip.Loop ? 0 : 1); w.Write(0f); w.Write(0); Bounds();
            }
        });
        if (sample) Block("SEQS", () =>
        {
            foreach (var (name, start) in new[] { ("Stand", 0), ("Stand Spin", 2000) })
            {
                Name(name); w.Write(start); w.Write(start + 1600); w.Write(new byte[16]); Bounds();
            }
        });
        Block("MTLS", () => Block(null, () =>
        {
            w.Write(0); w.Write(0); Header("LAYS", 1);
            w.Write(joints==null ? 28 : 68); w.Write(0); w.Write(0); w.Write(joints==null ? 0 : -1); w.Write(-1); w.Write(0); w.Write(1f);
            if (joints!=null)
            {
                w.Write(1f); w.Write(new byte[20]); w.Write(0); w.Write(1); w.Write(0); w.Write(0);
            }
        }));
        Header("TEXS", 268); w.Write(1); w.Write(new byte[264]);
        if (!sample) Header("GEOS", 0);
        else Block("GEOS", () => Block(null, () =>
        {
            Vector3 x = Vector3.UnitX, y = Vector3.UnitY, z = Vector3.UnitZ;
            Vector3[] normals = [x, -x, y, -y, z, -z];
            Header("VRTX", 24);
            foreach (var n in normals)
            {
                var a = n.Z == 0 ? z : x;
                var b = Vector3.Cross(n, a);
                Point((n-a-b)*16); Point((n+a-b)*16); Point((n+a+b)*16); Point((n-a+b)*16);
            }
            Header("NRMS", 24);
            foreach (var n in normals) for (int i = 0; i < 4; i++) Point(n);
            Header("PTYP", 1); w.Write(4); Header("PCNT", 1); w.Write(36);
            Header("PVTX", 36);
            for (int i = 0; i < 24; i += 4)
                foreach (int j in new[] { 0,1,2,0,2,3 }) w.Write((ushort)(i+j));
            Header("GNDX", 24); w.Write(new byte[24]);
            Header("MTGC", 1); w.Write(1); Header("MATS", 1); w.Write(1);
            w.Write(new byte[12]); Bounds(); w.Write(2); Bounds(); Bounds();
            Header("UVAS", 1); Header("UVBS", 24);
            for (int i = 0; i < 6; i++)
                foreach (float f in new float[] { 0,1, 1,1, 1,0, 0,0 }) w.Write(f);
        }));
        Block("BONE", () =>
        {
            for (int id = 0; id < (joints?.Count ?? (sample ? 2 : 1)); id++)
            {
                Block(null, () =>
                {
                    Name(joints?[id].Name ?? (id == 0 ? "Root" : "Cube"));
                    w.Write(id); w.Write(joints?[id].Parent ?? (id - 1)); w.Write(256);
                    animation?.Write(w,id);
                    if (!sample) return;
                    if (id == 0)
                    {
                        Header("KGTR", 3); w.Write(1); w.Write(-1);
                        w.Write(0); Point(default);
                        w.Write(800); Point(new(0,0,8));
                        w.Write(1600); Point(default);
                    }
                    else
                    {
                        Header("KGRT", 5); w.Write(1); w.Write(-1);
                        for (int i = 0; i <= 4; i++)
                        {
                            w.Write(2000 + i*400);
                            float half = i * MathF.PI / 4;
                            Point(new(0,0,MathF.Sin(half))); w.Write(MathF.Cos(half));
                        }
                    }
                });
                w.Write(!sample || id == 0 ? -1 : 0); w.Write(-1);
            }
        });
        Header("PIVT", joints!=null ? joints.Count*12 : sample ? 24 : 12);
        if (joints!=null) foreach (var joint in joints) Point(joint.Pivot);
        else
        {
            if (sample) Point(new(0,0,-16));
            Point(default);
        }
        return buffer.ToArray();
    }
}
