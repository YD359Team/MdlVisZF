using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Triangulated MDX has no quad connectivity. Walk the connected section
    // perpendicular to the picked edge, sharing positions but keeping seam rows.
    public int[] LoopCut(int id,MeshEdge seed,float fraction=.5f)
    {
        var mesh=Meshes[id];
        var p=mesh.Positions.ToArray();
        if ((uint)seed.A>=p.Length || (uint)seed.B>=p.Length || !(fraction>0 && fraction<1))
            throw new InvalidOperationException("Choose a valid edge and cut fraction.");
        var axis=Vector3.Normalize(p[seed.B]-p[seed.A]);
        var origin=Vector3.Lerp(p[seed.A],p[seed.B],fraction);
        if (!Finite(axis) || !Finite(origin)) throw new InvalidOperationException("Degenerate edge.");
        var distance=p.Select(v=>Vector3.Dot(v-origin,axis)).ToArray();
        var aliases=new Dictionary<Vector3,int>();
        for (int i=0;i<p.Length;i++) aliases.TryAdd(p[i],i);
        MeshEdge KeyOf(int a,int b)=>new(aliases[p[a]],aliases[p[b]]);
        bool Crosses(int a,int b)=>distance[a]<0 && distance[b]>0 || distance[a]>0 && distance[b]<0;
        var links=new Dictionary<MeshEdge,List<int>>();
        var indices=mesh.Indices.ToArray();
        bool found=false;
        for (int i=0;i<indices.Length;i++)
        {
            int a=indices[i],b=indices[i%3==2 ? i-2 : i+1];
            if (!Crosses(a,b)) continue;
            if (new MeshEdge(a,b)==seed) found=true;
            var key=KeyOf(a,b);
            if (!links.TryGetValue(key,out var group)) links[key]=group=[];
            group.Add(i/3);
        }
        if (!found) throw new InvalidOperationException("Select an edge crossing the cut.");
        var queue=new Queue<MeshEdge>();
        queue.Enqueue(KeyOf(seed.A,seed.B));
        var selected=new HashSet<int>();
        while (queue.TryDequeue(out var key))
        {
            if (links[key].Count>2) throw new InvalidOperationException("Ambiguous crossing on a non-manifold edge.");
            foreach (int face in links[key])
            {
                if (!selected.Add(face)) continue;
                for (int j=0;j<3;j++)
                {
                    int a=indices[face*3+j],b=indices[face*3+(j+1)%3];
                    if (!float.IsFinite(distance[a]) || distance[a]==0)
                        throw new InvalidOperationException("Cut passes through a vertex. Try a different percentage.");
                    if (Crosses(a,b)) queue.Enqueue(KeyOf(a,b));
                }
            }
        }
        var same=CompatibleRows(id,interpolateUv:true);
        var split=new Dictionary<MeshEdge,int>();
        var source=Enumerable.Range(0,p.Length).ToList();
        var positions=p.ToList();
        var uv=mesh.UV.ToArray().ToList();
        int Cut(int a,int b)
        {
            var edge=new MeshEdge(a,b);
            if (split.TryGetValue(edge,out int existing)) return existing;
            if (positions.Count>=65536) throw new InvalidOperationException("Vertex limit reached.");
            if (!same(a,b)) throw new InvalidOperationException("Cut requires matching normals, extra UVs and weights along crossed edges.");
            if (aliases[p[a]]>aliases[p[b]]) (a,b)=(b,a);
            float t=distance[a]/(distance[a]-distance[b]);
            var point=Vector3.Lerp(p[a],p[b],t);
            if (!Finite(point) || point==p[a] || point==p[b]) throw new InvalidOperationException("Cut too close to an endpoint.");
            int row=positions.Count;
            source.Add(a);
            positions.Add(point);
            if (uv.Count>0) uv.Add(Vector2.Lerp(uv[a],uv[b],t));
            return split[edge]=row;
        }
        var (counts,faces)=Rewrite(mesh,(f,a,b,c,list)=>{
            if (!selected.Contains(f)) { Triangle(list,a,b,c); return; }
            if (!Crosses(a,b)) (a,b,c)=(c,a,b);
            else if (!Crosses(a,c)) (a,b,c)=(b,c,a);
            int ab=Cut(a,b),ac=Cut(a,c);
            Triangle(list,a,ab,ac);
            Triangle(list,ab,b,c);
            Triangle(list,ab,c,ac);
        });
        if (Meshes.Sum(m=>m.Positions.Length)+split.Count>1_000_000)
            throw new InvalidOperationException("Vertex limit reached.");
        StoreTopology(id,source.Select(i=>mesh.Rows?[i] ?? i).ToArray(),positions.ToArray(),counts,faces,
            uv.ToArray(),source.ToArray());
        return Enumerable.Range(p.Length,split.Count).ToArray();
    }
}
