using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Scale one triangulated convex polygon toward its vertex centroid. Keep
    // the original perimeter and return face indices ready for region extrusion.
    public int[] InsetFaces(int id,IEnumerable<int> selection,float fraction=.2f)
    {
        if (!(fraction is >0 and <1)) throw new InvalidOperationException("Use an inset between 0 and 100%.");
        var mesh=Meshes[id];
        var selected=FaceSet(id,selection);
        var corners=new SortedSet<int>();
        var edges=new Dictionary<MeshEdge,(int From,int To,bool Shared)>();
        static InvalidOperationException Invalid()=>new("Select a single flat convex polygon without holes or interior vertices.");
        void Edge(int a,int b)
        {
            corners.Add(a);
            var key=new MeshEdge(a,b);
            if (edges.TryGetValue(key,out var prev))
            {
                if (prev.Shared || prev.From!=b) throw Invalid();
                edges[key]=(prev.From,prev.To,true);
            }
            else edges.Add(key,(a,b,false));
        }

        var points=mesh.Positions.Span;
        var indices=mesh.Indices.Span;
        Vector3 normal=default;
        foreach (int f in selected.Order())
        {
            int a=indices[3*f],b=indices[3*f+1],c=indices[3*f+2];
            var n=Vector3.Normalize(Vector3.Cross(points[b]-points[a],points[c]-points[a]));
            if (!Finite(n)) throw Invalid();
            if (normal==default) normal=n;
            else if (Vector3.Dot(n,normal)<.999999f) throw Invalid();
            Edge(a,b); Edge(b,c); Edge(c,a);
        }
        if (corners.Count!=selected.Count+2) throw Invalid();
        var next=new Dictionary<int,int>();
        foreach (var edge in edges.Values)
            if (!edge.Shared && !next.TryAdd(edge.From,edge.To)) throw Invalid();
        if (next.Count!=corners.Count) throw Invalid();
        int cursor=corners.Min;
        var visited=new HashSet<int>();
        double rotation=0;
        for (int i=0;i<corners.Count;i++)
        {
            if (!visited.Add(cursor)) throw Invalid();
            int b=next[cursor],c=next[b];
            var u=points[b]-points[cursor];
            var v=points[c]-points[b];
            float turn=Vector3.Dot(normal,Vector3.Cross(u,v));
            if (turn<0) throw Invalid();
            rotation+=Math.Atan2(turn,Vector3.Dot(u,v));
            cursor=b;
        }
        if (cursor!=corners.Min || !double.IsFinite(rotation) || Math.Abs(rotation-Math.Tau)>.001) throw Invalid();
        if (points.Length+corners.Count>65536 || Meshes.Sum(m=>m.Positions.Length)+corners.Count>1_000_000)
            throw new InvalidOperationException("Vertex limit reached.");

        Vector3 center=default;
        Vector2 uvCenter=default;
        foreach (int row in corners)
        {
            center+=points[row]/corners.Count;
            if (!mesh.UV.IsEmpty) uvCenter+=mesh.UV.Span[row]/corners.Count;
        }
        int count=points.Length+corners.Count;
        var kept=Enumerable.Range(0,points.Length).Concat(corners).ToArray();
        var inner=new Dictionary<int,int>();
        var positions=new Vector3[count];
        points.CopyTo(positions);
        var uv=mesh.UV.IsEmpty ? Array.Empty<Vector2>() : new Vector2[count];
        mesh.UV.Span.CopyTo(uv);
        for (int i=points.Length;i<count;i++)
        {
            int source=kept[i];
            inner.Add(source,i);
            positions[i]=Vector3.Lerp(points[source],center,fraction);
            if (positions[i]==points[source]) throw Invalid();
            if (uv.Length!=0) uv[i]=Vector2.Lerp(uv[source],uvCenter,fraction);
        }
        var caps=new List<int>();
        var (counts,faces)=Rewrite(mesh,(f,a,b,c,list)=>{
            if (!selected.Contains(f)) { Triangle(list,a,b,c); return; }
            caps.Add(list.Count/3);
            Add(inner[a],inner[b],inner[c]);
            Ring(a,b); Ring(b,c); Ring(c,a);
            void Ring(int x,int y)
            {
                if (edges[new(x,y)].Shared) return;
                Add(x,y,inner[y]);
                Add(x,inner[y],inner[x]);
            }
            void Add(int x,int y,int z)
            {
                var area=Vector3.Cross(positions[y]-positions[x],positions[z]-positions[x]);
                if (!(Vector3.Dot(normal,area)>0)) throw Invalid();
                Triangle(list,x,y,z);
            }
        });
        StoreTopology(id,kept.Select(i=>mesh.Rows?[i] ?? i).ToArray(),positions,counts,faces,uv,kept);
        return caps.ToArray();
    }
}
