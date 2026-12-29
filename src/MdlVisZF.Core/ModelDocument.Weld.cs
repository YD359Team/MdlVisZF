using System.Buffers.Binary;
using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Retained MDX attributes are copied by original row on export. Compare those
    // bytes too, including UV sets which are not exposed in the UV editor.
    private Func<int,int,bool> CompatibleRows(int id,bool interpolateUv=false)
    {
        var mesh=Meshes[id];
        var original=Original[id];
        int n=original.Positions.Length;
        List<(int Start,int Stride)> fields=[];
        if (original.PositionOffset!=0)
        {
            int Int(int p)=>BinaryPrimitives.ReadInt32LittleEndian(_source.AsSpan(p));
            int record=checked((int)original.PositionOffset-12);
            int limit=checked(record+Int(record));
            int cursor=record+12+12*n;
            bool At(ReadOnlySpan<byte> tag)=>cursor<=limit-8 && _source.AsSpan(cursor,4).SequenceEqual(tag);
            void Attribute(int stride)
            {
                int count=Int(cursor+4);
                cursor+=8;
                if (count==0) return;
                if (count!=n || limit-cursor<n*stride) throw new InvalidDataException("Incomplete weld attributes.");
                fields.Add((cursor,stride));
                cursor+=n*stride;
            }
            Attribute(12);
            cursor=record+original.AttributeOffset;
            if (At("TANG"u8)) Attribute(16);
            if (At("SKIN"u8)) cursor+=8+original.Skin.Length*(_index.Version>=1400 ? 2 : 1);
            if (At("UVAS"u8))
            {
                int layers=Int(cursor+4);
                cursor=record+original.UVOffset+8*n;
                for (int i=1;i<layers;i++)
                {
                    if (!At("UVBS"u8)) throw new InvalidDataException("Incomplete UV set.");
                    Attribute(8);
                }
            }
        }
        if (mesh.HasSkin && mesh.Skin.Length!=mesh.Positions.Length*8 ||
            mesh.Groups.Length!=0 && mesh.Groups.Length!=mesh.Positions.Length)
            throw new InvalidDataException("Incomplete vertex bindings.");
        return (a,b)=>{
            if (!interpolateUv && !mesh.UV.IsEmpty && mesh.UV.Span[a]!=mesh.UV.Span[b]) return false;
            if (mesh.Groups.Length!=0 && mesh.Groups[a]!=mesh.Groups[b]) return false;
            if (mesh.HasSkin && !mesh.Skin.AsSpan(a*8,8).SequenceEqual(mesh.Skin.AsSpan(b*8,8))) return false;
            int x=mesh.Rows?[a] ?? a,y=mesh.Rows?[b] ?? b;
            if (x==y) return true;
            if (mesh.GeneratedNormals is { } normals && normals[x]!=normals[y]) return false;
            foreach (var (start,stride) in fields)
                if (!_source.AsSpan(start+x*stride,stride).SequenceEqual(_source.AsSpan(start+y*stride,stride))) return false;
            return true;
        };
    }

    public int[] WeldVertices(int id,IEnumerable<int> selection,float distance=0)
    {
        if (!float.IsFinite(distance) || distance<0) throw new InvalidOperationException("Use a non-negative weld distance.");
        var mesh=Meshes[id];
        var keys=Selection(id,selection);
        if (keys.Length<2) throw new InvalidOperationException("Choose at least two vertices.");
        var matches=CompatibleRows(id);
        var parents=Enumerable.Range(0,mesh.Positions.Length).ToArray();
        var cells=new Dictionary<(double,double,double),List<int>>();
        int range=distance==0 ? 0 : 1;
        double Cell(float x)=>distance==0 ? x : Math.Floor((double)x/distance);
        double radius=(double)distance*distance;
        int budget=4_000_000,removed=0;
        // Only keep representatives in the grid. A chain of near neighbours
        // cannot move the last point farther than the requested distance.
        foreach (int row in keys)
        {
            var p=mesh.Positions.Span[row];
            var cell=(Cell(p.X),Cell(p.Y),Cell(p.Z));
            int best=row;
            double nearest=radius;
            for (int dx=-range;dx<=range;dx++)
            for (int dy=-range;dy<=range;dy++)
            for (int dz=-range;dz<=range;dz++)
            {
                if (!cells.TryGetValue((cell.Item1+dx,cell.Item2+dy,cell.Item3+dz),out var candidates)) continue;
                foreach (int other in candidates)
                {
                    if (--budget<0) throw new InvalidOperationException("Too many overlapping rows. Weld a smaller selection.");
                    var q=mesh.Positions.Span[other];
                    double x=(double)p.X-q.X,y=(double)p.Y-q.Y,z=(double)p.Z-q.Z;
                    double d=x*x+y*y+z*z;
                    if (d>nearest || d==nearest && other>=best || !matches(row,other)) continue;
                    nearest=d;
                    best=other;
                }
            }
            if (best!=row) { parents[row]=best; removed++; continue; }
            if (!cells.TryGetValue(cell,out var bucket)) cells.Add(cell,bucket=[]);
            bucket.Add(row);
        }
        if (removed==0) return keys;
        var keep=Enumerable.Range(0,parents.Length).Where(i=>parents[i]==i).ToArray();
        var map=new int[parents.Length];
        for (int i=0;i<keep.Length;i++) map[keep[i]]=i;
        foreach (int i in keys) if (parents[i]!=i) map[i]=map[parents[i]];
        // Remove only triangles collapsed or made redundant by this operation.
        // Opposite winding and separate primitive groups can be intentional.
        static long Face(int a,int b,int c)
        {
            if (b<a && b<=c) (a,b,c)=(b,c,a);
            else if (c<a && c<b) (a,b,c)=(c,a,b);
            return ((long)a<<32)|((long)b<<16)|(uint)c;
        }
        var affected=new bool[parents.Length];
        foreach (int i in keys) if (parents[i]!=i) affected[parents[i]]=true;
        var seen=new Dictionary<long,long>();
        int group=0,end=0;
        var (counts,faces)=Rewrite(mesh,(face,a,b,c,list)=>{
            while (face*3>=end) { end+=mesh.PrimitiveCounts[group++]; seen.Clear(); }
            int x=map[a],y=map[b],z=map[c];
            if (affected[parents[a]] || affected[parents[b]] || affected[parents[c]])
            {
                if (x==y && a!=b || y==z && b!=c || z==x && c!=a) return;
                long key=Face(x,y,z),original=Face(a,b,c);
                if (!seen.TryAdd(key,original) && seen[key]!=original) return;
            }
            Triangle(list,x,y,z);
        });
        StoreTopology(id,keep.Select(i=>mesh.Rows?[i] ?? i).ToArray(),
            keep.Select(i=>mesh.Positions.Span[i]).ToArray(),counts,faces,
            mesh.UV.IsEmpty ? [] : keep.Select(i=>mesh.UV.Span[i]).ToArray(),keep);
        return keys.Where(i=>parents[i]==i).Select(i=>map[i]).ToArray();
    }
}
