using System.Numerics;

namespace MdlVisZF.Core;

public readonly record struct MeshEdge
{
    public int A { get; }
    public int B { get; }
    public MeshEdge(int a, int b) => (A,B) = a < b ? (a,b) : (b,a);
}

public sealed partial class ModelDocument
{
    private static int[] SourceRows(Geoset mesh) =>
        mesh.Rows ?? Enumerable.Range(0, mesh.Positions.Length).ToArray();

    // Preserve each PTYP/PCNT group, including groups left with zero triangles.
    private static (int[] Counts, List<ushort> Faces) Rewrite(Geoset mesh,
        Action<int,int,int,int,List<ushort>> triangle)
    {
        var indices = mesh.Indices.Span;
        int[] counts = new int[mesh.PrimitiveCounts.Length];
        List<ushort> faces = [];
        int i = 0;
        for (int group = 0; group < counts.Length; group++)
        {
            int before = faces.Count, end = i + mesh.PrimitiveCounts[group];
            for (; i < end; i += 3)
                triangle(i/3, indices[i], indices[i+1], indices[i+2], faces);
            counts[group] = faces.Count - before;
        }
        return (counts, faces);
    }

    private static void Triangle(List<ushort> list, int a, int b, int c)
    {
        if (list.Count >= 3_000_000) throw new InvalidOperationException("Triangle limit reached.");
        list.Add(checked((ushort)a));
        list.Add(checked((ushort)b));
        list.Add(checked((ushort)c));
    }

    private HashSet<int> FaceSet(int id, IEnumerable<int> selection)
    {
        var set = selection.ToHashSet();
        if (set.Count == 0 || set.Any(i => (uint)i >= Meshes[id].Indices.Length / 3))
            throw new InvalidOperationException("Select faces first.");
        return set;
    }

    public void DeleteFaces(int id, IEnumerable<int> selection, bool cut = false)
    {
        var mesh = Meshes[id];
        var remove = FaceSet(id, selection);
        Fragment? fragment = null;
        if (cut)
        {
            var keys = new HashSet<int>();
            foreach (int f in remove)
                for (int j = 0; j < 3; j++) keys.Add(mesh.Indices.Span[3*f+j]);
            fragment = new(id, mesh, keys.Order().ToArray(), Offset(mesh), remove);
        }
        var (counts, faces) = Rewrite(mesh, (f,a,b,c,list) =>
        {
            if (!remove.Contains(f)) Triangle(list,a,b,c);
        });
        StoreTopology(id, SourceRows(mesh), mesh.Positions.ToArray(), counts, faces, mesh.UV.ToArray());
        if (fragment != null) _clipboard = fragment;
    }

    public void CreateFace(int id, IEnumerable<int> selection)
    {
        var mesh = Meshes[id];
        var ordered = selection.Distinct().ToArray();
        Selection(id, ordered);
        var keys = ordered.DistinctBy(i => mesh.Positions.Span[i]).ToArray();
        if (keys.Length != 3 || mesh.PrimitiveCounts.Length == 0)
            throw new InvalidOperationException("Choose three distinct corners.");
        var p = mesh.Positions.Span;
        var normal = Vector3.Cross(p[keys[1]]-p[keys[0]], p[keys[2]]-p[keys[0]]);
        if (!Finite(normal) || normal.LengthSquared() == 0)
            throw new InvalidOperationException("Degenerate triangle.");
        var indices = mesh.Indices.Span;
        var corners = keys.Select(i => mesh.Positions.Span[i]).ToHashSet();
        for (int i = 0; i < indices.Length; i += 3)
            if (corners.Contains(p[indices[i]]) && corners.Contains(p[indices[i+1]]) && corners.Contains(p[indices[i+2]]))
                throw new InvalidOperationException("Face already exists.");
        var faces = mesh.Indices.ToArray().ToList();
        Triangle(faces,keys[0],keys[1],keys[2]);
        var counts = mesh.PrimitiveCounts.ToArray();
        counts[^1] += 3;
        StoreTopology(id, SourceRows(mesh), mesh.Positions.ToArray(), counts, faces, mesh.UV.ToArray());
    }

    public int MergeVertices(int id, IEnumerable<int> selection)
    {
        var mesh = Meshes[id];
        var keys = Selection(id, selection);
        if (keys.Length < 2) throw new InvalidOperationException("Choose at least two vertices.");
        var center = GeometryTransform.Center(mesh, keys);
        var remove = keys.Skip(1).ToHashSet();
        var keep = Enumerable.Range(0, mesh.Positions.Length).Where(i => !remove.Contains(i)).ToArray();
        var map = new int[mesh.Positions.Length];
        for (int j = 0; j < keep.Length; j++) map[keep[j]] = j;
        foreach (int i in remove) map[i] = keys[0];
        var (counts, faces) = Rewrite(mesh, (_,a,b,c,list) =>
        {
            (a,b,c) = (map[a],map[b],map[c]);
            if (a != b && b != c && a != c) Triangle(list,a,b,c);
        });
        var positions = keep.Select(i => mesh.Positions.Span[i]).ToArray();
        positions[keys[0]] = center;
        StoreTopology(id, keep.Select(i => mesh.Rows?[i] ?? i).ToArray(), positions, counts, faces,
            mesh.UV.IsEmpty ? [] : keep.Select(i => mesh.UV.Span[i]).ToArray(), keep);
        return keys[0];
    }

    public int[] ExtrudeIndividual(int id,IEnumerable<int> selection,float distance=0)
    {
        var mesh=Meshes[id];
        var selected=FaceSet(id,selection);
        int n=mesh.Positions.Length,extra=selected.Count*3;
        if (n+extra>65536 || Meshes.Sum(m=>m.Positions.Length)+extra>1_000_000)
            throw new InvalidOperationException("Vertex limit reached.");
        if (!float.IsFinite(distance)) throw new InvalidOperationException("Enter a finite extrusion distance.");
        var positions=new Vector3[n+extra];
        mesh.Positions.Span.CopyTo(positions);
        var kept=Enumerable.Range(0,n+extra).ToArray();
        int next=n;
        var (counts,faces)=Rewrite(mesh,(f,a,b,c,list)=>{
            if (!selected.Contains(f)) { Triangle(list,a,b,c); return; }
            var ab=positions[b]-positions[a];
            var ac=positions[c]-positions[a];
            var normal=Vector3.Normalize(Vector3.Cross(ab,ac));
            float length=distance!=0 ? distance :
                Math.Min(ab.Length(),Math.Min(ac.Length(),(ac-ab).Length()))*.25f;
            var delta=normal*length;
            if (!Finite(delta) || delta==default) throw new InvalidOperationException("Degenerate face in selection.");
            int Copy(int source)
            {
                kept[next]=source;
                positions[next]=positions[source]+delta;
                if (positions[next]==positions[source]) throw new InvalidOperationException("Extrusion is too small.");
                return next++;
            }
            int x=Copy(a),y=Copy(b),z=Copy(c);
            Triangle(list,x,y,z);
            void Wall(int r,int s,int u,int v)
            {
                Triangle(list,r,s,v);
                Triangle(list,r,v,u);
            }
            Wall(a,b,x,y); Wall(b,c,y,z); Wall(c,a,z,x);
        });
        StoreTopology(id,kept.Select(i=>mesh.Rows?[i] ?? i).ToArray(),positions,counts,faces,
            mesh.UV.IsEmpty ? [] : kept.Select(i=>mesh.UV.Span[i]).ToArray(),kept);
        return Enumerable.Range(n,extra).ToArray();
    }

    public int[] ExtrudeFaces(int id, IEnumerable<int> selection, Vector3 delta)
    {
        var mesh = Meshes[id];
        var selected = FaceSet(id, selection);
        int n = mesh.Positions.Length;
        var top = new Dictionary<int,int>();
        var edges = new Dictionary<MeshEdge,(int A,int B,bool Shared)>();
        Vector3 normal = default;
        float shortest = float.PositiveInfinity;
        void Edge(int a, int b)
        {
            var key = new MeshEdge(a,b);
            if (edges.TryGetValue(key, out var first))
            {
                if (first.Shared || first.A == a) throw new InvalidOperationException("Inconsistent face winding or non-manifold selection.");
                edges[key] = (first.A, first.B, true);
            }
            else edges.Add(key, (a,b,false));
            top.TryAdd(a, n + top.Count);
            shortest = Math.Min(shortest, Vector3.Distance(mesh.Positions.Span[a],mesh.Positions.Span[b]));
        }
        var p = mesh.Positions.Span;
        var indices = mesh.Indices.Span;
        foreach (int f in selected.Order())
        {
            int a = indices[f*3], b = indices[f*3+1], c = indices[f*3+2];
            normal += Vector3.Cross(p[b]-p[a], p[c]-p[a]);
            Edge(a,b); Edge(b,c); Edge(c,a);
        }
        if (edges.Values.All(e => e.Shared)) throw new InvalidOperationException("Choose an open region.");
        if (n + top.Count > 65536 || Meshes.Sum(m => m.Positions.Length) + top.Count > 1_000_000)
            throw new InvalidOperationException("Vertex limit reached.");
        if (delta == default) delta = Vector3.Normalize(normal) * (shortest * .25f);
        if (!Finite(delta) || delta == default) throw new InvalidOperationException("Enter an extrusion vector in X/Y/Z.");
        var (counts, faces) = Rewrite(mesh, (f,a,b,c,list) =>
        {
            if (!selected.Contains(f)) { Triangle(list,a,b,c); return; }
            Triangle(list,top[a],top[b],top[c]);
            Wall(a,b); Wall(b,c); Wall(c,a);
            void Wall(int x, int y)
            {
                if (edges[new(x,y)].Shared) return;
                if (Vector3.Cross(mesh.Positions.Span[y]-mesh.Positions.Span[x],delta).LengthSquared() == 0)
                    throw new InvalidOperationException("Extrusion parallel to an edge.");
                Triangle(list,x,y,top[y]);
                Triangle(list,x,top[y],top[x]);
            }
        });
        var rows = new int[n + top.Count];
        var positions = new Vector3[rows.Length];
        var kept = Enumerable.Range(0,rows.Length).ToArray();
        SourceRows(mesh).CopyTo(rows,0);
        p.CopyTo(positions);
        Vector2[] uv = mesh.UV.IsEmpty ? [] : new Vector2[rows.Length];
        mesh.UV.Span.CopyTo(uv);
        foreach (var (source,target) in top)
        {
            positions[target] = p[source]+delta;
            kept[target] = source;
            rows[target] = rows[source];
            if (uv.Length > 0) uv[target] = uv[source];
        }
        StoreTopology(id,rows,positions,counts,faces,uv,kept);
        return top.Values.ToArray();
    }
}
