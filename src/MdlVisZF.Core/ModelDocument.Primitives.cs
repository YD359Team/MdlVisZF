using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public enum Primitive { Cube, Sphere, Cylinder, Plane }

public sealed partial class ModelDocument
{
    public int AddPrimitive(Primitive kind, uint material = 0)
    {
        return AppendGeometry(BuildPrimitive(kind,material));
    }

    // Place beside the current LOD in model space. Hidden LODs must not set the scale.
    public int AddBeside(Primitive kind, uint material, int lod)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var mesh in Meshes)
        {
            if (mesh.LevelOfDetail >= 0 && mesh.LevelOfDetail != lod) continue;
            var offset = Offset(mesh);
            foreach (var point in mesh.Positions.Span)
            {
                min = Vector3.Min(min, point + offset);
                max = Vector3.Max(max, point + offset);
            }
        }
        if (min.X > max.X) return AddPrimitive(kind, material);
        var extent = max - min;
        float span = Math.Max(extent.X, Math.Max(extent.Y, extent.Z));
        float half = span > 0 ? Math.Min(16, span / 6) : 16;
        var center = min * .5f + max * .5f;
        center.X = max.X + half * 1.2f;
        var shape = BuildPrimitive(kind, material);
        var positions = shape.Positions.ToArray();
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i] = center + positions[i] * (half / 16);
            if (!Finite(positions[i])) throw new InvalidOperationException("Placement out of range.");
        }
        return AppendGeometry(shape with { Positions = positions });
    }

    private int AppendGeometry(Geoset mesh,SurfaceCopy? surface=null)
    {
        if (!_index.Chunks.Any(c => c.Tag == "GEOS"))
            throw new InvalidOperationException("No geometry section. Use New model first.");
        int id = Meshes.Count;
        if (id >= 4096 || Meshes.Sum(m => m.Positions.Length) + mesh.Positions.Length > 1_000_000 ||
            Meshes.Sum(m => m.Indices.Length) + mesh.Indices.Length > 3_000_000)
            throw new InvalidOperationException("Geometry limit reached.");
        _original.Add(mesh);
        _current.Add(mesh);
        try { Rebuild(); }
        catch
        {
            _original.RemoveAt(id);
            _current.RemoveAt(id);
            throw;
        }
        Remember(new Change(id,null,new(mesh,default),mesh.Positions.Length*64L + mesh.Indices.Length*2L +
            (surface==null ? 0 : surface.Material.Length+surface.Ids.Length*268L), Surface:surface));
        return id;
    }

    private static Geoset BuildPrimitive(Primitive type, uint material)
    {
        List<Vector3> positions = [], normals = [];
        List<Vector2> uv = [];
        List<ushort> triangles = [];
        void Vertex(Vector3 point, Vector3 normal, float u, float v)
        {
            positions.Add(point*16);
            normals.Add(normal);
            uv.Add(new(u,v));
        }
        void Quad(Vector3 center, Vector3 normal, Vector3 a)
        {
            var b = Vector3.Cross(normal,a);
            int i = positions.Count;
            Vertex(center-a-b,normal,0,1);
            Vertex(center+a-b,normal,1,1);
            Vertex(center+a+b,normal,1,0);
            Vertex(center-a+b,normal,0,0);
            Triangle(triangles,i,i+1,i+2);
            Triangle(triangles,i,i+2,i+3);
        }
        const int slices = 24;
        static Vector3 Radial(int i)
        {
            var (sin,cos) = MathF.SinCos((i%slices)*MathF.Tau/slices);
            return new(cos,sin,0);
        }
        var z = Vector3.UnitZ;
        switch (type)
        {
            case Primitive.Cube:
                foreach (var n in new[] { Vector3.UnitX,-Vector3.UnitX,Vector3.UnitY,-Vector3.UnitY,z,-z })
                    Quad(n,n,n.Z == 0 ? z : Vector3.UnitX);
                break;
            case Primitive.Plane:
                Quad(default,z,Vector3.UnitX);
                break;
            case Primitive.Sphere:
                const int rings = 12;
                for (int j = 0; j <= rings; j++)
                {
                    float angle = MathF.PI*(j/(float)rings-.5f);
                    for (int i = 0; i <= slices; i++)
                    {
                        var n = j == 0 ? -z : j == rings ? z : Radial(i)*MathF.Cos(angle)+z*MathF.Sin(angle);
                        Vertex(n,n,i/(float)slices,1-j/(float)rings);
                        if (i == slices || j == rings) continue;
                        int a = j*(slices+1)+i, b = a+slices+1;
                        if (j > 0) Triangle(triangles,a,a+1,b+1);
                        if (j < rings-1) Triangle(triangles,a,b+1,b);
                    }
                }
                break;
            case Primitive.Cylinder:
                for (int i = 0; i <= slices; i++)
                {
                    var n = Radial(i);
                    Vertex(n-z,n,i/(float)slices,1);
                    Vertex(n+z,n,i/(float)slices,0);
                    if (i == slices) continue;
                    Triangle(triangles,2*i,2*i+2,2*i+3);
                    Triangle(triangles,2*i,2*i+3,2*i+1);
                }
                foreach (int sign in new[] { -1,1 })
                {
                    int center = positions.Count;
                    Vertex(sign*z,sign*z,.5f,.5f);
                    for (int i = 0; i < slices; i++)
                    {
                        var n = Radial(i);
                        Vertex(n+sign*z,sign*z,.5f+n.X*.5f,.5f-n.Y*.5f);
                        int a = center+1+i, b = center+1+(i+1)%slices;
                        Triangle(triangles,center,sign > 0 ? a : b,sign > 0 ? b : a);
                    }
                }
                break;
            default: throw new ArgumentOutOfRangeException(nameof(type));
        }
        return new(positions.ToArray(),triangles.ToArray(),material,-1)
        {
            UV = uv.ToArray(), GeneratedNormals = normals.ToArray(), Groups = new byte[positions.Count],
            Matrices = [[0]], PrimitiveCounts = [triangles.Count]
        };
    }

    private static void WriteGenerated(BinaryWriter w, Geoset mesh, Vector3 offset, uint version)
    {
        void Header(string tag, int count) { w.Write(Encoding.ASCII.GetBytes(tag)); w.Write(count); }
        void Point(Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        long start = w.BaseStream.Position;
        w.Write(0);
        int count = mesh.Positions.Length;
        Header("VRTX",count);
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var p in mesh.Positions.Span)
        {
            Point(p+offset);
            min = Vector3.Min(min,p+offset);
            max = Vector3.Max(max,p+offset);
        }
        Header("NRMS",count);
        for (int i = 0; i < count; i++) Point(mesh.GeneratedNormals![mesh.Rows?[i] ?? i]);
        Header("PTYP",1); w.Write(4);
        Header("PCNT",1); w.Write(mesh.Indices.Length);
        Header("PVTX",mesh.Indices.Length);
        foreach (var index in mesh.Indices.Span) w.Write(index);
        WriteGroups(w, mesh);
        w.Write(mesh.MaterialId); w.Write(0); w.Write(0);
        if (version > 800) { w.Write(-1); w.Write(new byte[80]); }
        if (count == 0) min = max = default;
        w.Write((max*.5f-min*.5f).Length()); Point(min); Point(max); w.Write(0);
        if (mesh.HasSkin)
        {
            Header("SKIN",mesh.Skin.Length);
            foreach (ushort value in mesh.Skin)
                if (version>=1400) w.Write(value); else w.Write(checked((byte)value));
        }
        Header("UVAS",1); Header("UVBS",count);
        foreach (var p in mesh.UV.Span) { w.Write(p.X); w.Write(p.Y); }
        long end = w.BaseStream.Position;
        w.BaseStream.Position = start;
        w.Write((int)(end-start));
        w.BaseStream.Position = end;
    }
}
