using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

internal static partial class FbxReader
{
    // One skin per geometry. Keep weights in FBX control-point space until UV and normal seams split.
    private sealed class Skeleton
    {
        private readonly Dictionary<long,Matrix4x4> _bind=[];
        private readonly Dictionary<long,int> _ids=[];
        private readonly Dictionary<long,List<(int Bone,Node Cluster)>> _clusters=[];

        private static Matrix4x4 Matrix(double[] v)
        {
            if (v.Length!=16 || v.Any(x=>!float.IsFinite((float)x))) throw Bad("bind matrix");
            return new((float)v[0],(float)v[1],(float)v[2],(float)v[3],
                (float)v[4],(float)v[5],(float)v[6],(float)v[7],
                (float)v[8],(float)v[9],(float)v[10],(float)v[11],
                (float)v[12],(float)v[13],(float)v[14],(float)v[15]);
        }

        public Skeleton(List<Node> objects,ILookup<long,long> links,Matrix4x4 basis,List<RigNode> joints)
        {
            var bones=objects.Where(o=>o.Tag=="Model" && o.At(2) as string=="LimbNode").ToArray();
            if (bones.Length is <1 or >256) throw Bad("skeleton. Use 1–256 bones");
            foreach (var b in bones) _ids.Add(b.Id,_ids.Count);
            foreach (var pose in objects.Where(o=>o.Tag=="Pose" && o.At(2) as string=="BindPose"))
            foreach (var item in pose.Children.Where(n=>n.Tag=="PoseNode"))
            {
                long id=item.Get("Node")?.Id ?? throw Bad("pose ID");
                var matrix=Matrix(item.ArrayOf<double[]>("Matrix"));
                if (_bind.TryGetValue(id,out var previous) && previous!=matrix) throw Bad("conflicting bind poses");
                _bind[id]=matrix;
            }
            var owner=links.SelectMany(g=>g.Select(target=>(Child:g.Key,Parent:target))).ToLookup(p=>p.Parent,p=>p.Child);
            var skins=new Dictionary<long,long>();
            foreach (var skin in objects.Where(o=>o.Tag=="Deformer" && o.At(2) as string=="Skin"))
            {
                long geo=links[skin.Id].Single();
                if (!_clusters.TryAdd(geo,[])) throw Bad("multiple skins on one mesh");
                skins.Add(skin.Id,geo);
            }
            foreach (var cluster in objects.Where(o=>o.Tag=="Deformer" && o.At(2) as string=="Cluster"))
            {
                if (!skins.TryGetValue(links[cluster.Id].Single(),out long geo)) throw Bad("cluster link");
                long joint=owner[cluster.Id].Single(_ids.ContainsKey);
                if (cluster.Get("TransformLink")!=null)
                    _bind.TryAdd(joint,Matrix(cluster.ArrayOf<double[]>("TransformLink")));
                _clusters[geo].Add((_ids[joint],cluster));
            }
            HashSet<string> names=new(StringComparer.OrdinalIgnoreCase);
            foreach (var bone in bones)
            {
                int id=_ids[bone.Id];
                string name=(bone.At(1) as string ?? "").Split('\0')[0].Trim();
                if (name.Length==0) name=$"Bone{id}";
                if (Encoding.UTF8.GetByteCount(name)>79 || name.Any(char.IsControl) || !names.Add(name))
                    throw Bad("bone names. Use unique names of at most 79 UTF-8 bytes");
                int parent=_ids.GetValueOrDefault(links[bone.Id].Where(_ids.ContainsKey).SingleOrDefault(),-1);
                if (!_bind.TryGetValue(bone.Id,out var global)) throw Bad($"missing bind pose for {name}");
                var pivot=Vector3.Transform(global.Translation,basis);
                if (!float.IsFinite(pivot.LengthSquared())) throw Bad("pivot");
                joints.Add(new(name,id,parent,pivot,false));
            }
        }

        public bool Bind(long instance,out Matrix4x4 matrix)=>_bind.TryGetValue(instance,out matrix);

        public Geoset Apply(Node geo,Geoset mesh,List<int> sources)
        {
            if (!_clusters.TryGetValue(geo.Id,out var clusters))
                throw Bad("unskinned object. Export only skinned meshes or use static import");
            int count=geo.ArrayOf<double[]>("Vertices").Length/3;
            var used=sources.ToHashSet();
            Dictionary<int,Dictionary<int,double>> weights=[];
            foreach (var (bone,cluster) in clusters)
            {
                if (cluster.Get("Indexes")==null && cluster.Get("Weights")==null) continue;
                int[] points=cluster.ArrayOf<int[]>("Indexes");
                double[] values=cluster.ArrayOf<double[]>("Weights");
                if (points.Length!=values.Length) throw Bad("cluster lengths");
                for (int i=0;i<points.Length;i++)
                {
                    int point=points[i];
                    double w=values[i];
                    if ((uint)point>=count || !double.IsFinite(w) || w<0) throw Bad("skin weight");
                    if (w==0 || !used.Contains(point)) continue;
                    if (!weights.TryGetValue(point,out var slots)) weights.Add(point,slots=[]);
                    slots[bone]=slots.GetValueOrDefault(bone)+w;
                    if (slots.Count>4) throw Bad($"point {point} has more than four weights. Use Limit Total in Blender");
                }
            }
            ushort[] skin=new ushort[sources.Count*8];
            byte[] groups=new byte[sources.Count];
            List<int[]> matrices=[];
            Dictionary<int,byte> dominant=[];
            for (int v=0;v<sources.Count;v++)
            {
                if (!weights.TryGetValue(sources[v],out var slots)) throw Bad($"unweighted point {sources[v]}");
                double sum=slots.Values.Sum();
                if (!double.IsFinite(sum)) throw Bad("weight sum");
                // Largest remainder quantization preserves the byte total of 255.
                int offset=v*8,k=0,left=255;
                var fractions=new double[4];
                foreach (var (bone,w) in slots.OrderByDescending(s=>s.Value).ThenBy(s=>s.Key))
                {
                    double exact=w/sum*255;
                    ushort packed=(ushort)exact;
                    skin[offset+k]=(ushort)bone;
                    skin[offset+4+k]=packed;
                    fractions[k++]=exact-packed;
                    left-=packed;
                }
                while (left-->0)
                {
                    int i=Array.IndexOf(fractions,fractions.Max());
                    skin[offset+4+i]++;
                    fractions[i]=-1;
                }
                int primary=skin[offset];
                if (!dominant.ContainsKey(primary))
                {
                    dominant.Add(primary,(byte)matrices.Count);
                    matrices.Add([primary]);
                }
                groups[v]=dominant[primary];
            }
            return mesh with { Skin=skin,Groups=groups,Matrices=matrices.ToArray() };
        }
    }
}
