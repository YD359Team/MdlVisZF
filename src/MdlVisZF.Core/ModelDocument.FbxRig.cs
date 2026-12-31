using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    private sealed class Cluster(long id,int mesh,int bone)
    {
        public long Id { get; }=id;
        public int Mesh { get; }=mesh;
        public int Bone { get; }=bone;
        public List<int> Indices { get; }=[];
        public List<double> Weights { get; }=[];
    }

    private static long JointId(int id)=>100_000L+2L*id;
    private static long SkinId(int mesh)=>20_000L+mesh;

    // Aggregate repeated influences before writing one weight per control point per cluster.
    private List<Cluster> Clusters(int[] ids,Dictionary<int,RigNode> joints,long budget)
    {
        if (joints.Count==0) throw new InvalidOperationException("This model has no editable skeleton.");
        List<Cluster> result=[];
        budget-=joints.Count*1024L+ids.Length*200L;
        foreach (int id in ids)
        {
            var mesh=Meshes[id];
            if (mesh.HasSkin && mesh.Skin.Length != mesh.Positions.Length * 8)
                throw new InvalidDataException($"G{id} has incomplete SKIN data.");
            Dictionary<int,Cluster> byBone=[];
            Dictionary<int,int> weights=[];
            for (int v=0;v<mesh.Positions.Length;v++)
            {
                weights.Clear();
                if (mesh.HasSkin)
                {
                    var skin=mesh.Skin.AsSpan(v*8,8);
                    for (int i=0;i<4;i++)
                        if (skin[i+4]!=0) weights[skin[i]]=weights.GetValueOrDefault(skin[i])+skin[i+4];
                }
                else
                {
                    if (!mesh.CompleteGroups || v>=mesh.Groups.Length || mesh.Groups[v]>=mesh.Matrices.Length)
                        throw new InvalidDataException($"G{id} has incomplete matrix groups.");
                    foreach (int bone in mesh.Matrices[mesh.Groups[v]])
                        weights[bone]=weights.GetValueOrDefault(bone)+1;
                }
                int sum=weights.Values.Sum();
                if (sum==0) throw new InvalidDataException($"G{id} vertex {v} has no bone weight.");
                foreach (var (bone,weight) in weights)
                {
                    if (!joints.ContainsKey(bone)) throw new InvalidDataException($"G{id} references missing bone #{bone}.");
                    if (!byBone.TryGetValue(bone,out var group))
                    {
                        group=new Cluster(5_000_000_000L+result.Count,id,bone);
                        byBone.Add(bone,group);
                        result.Add(group);
                        budget-=1024;
                    }
                    if ((budget-=12)<0) throw new InvalidOperationException("Rigged FBX exceeds 64 MiB.");
                    group.Indices.Add(v);
                    group.Weights.Add((double)weight/sum);
                }
            }
        }
        return result;
    }

    // Warcraft pivots are absolute. FBX models translate relative to their parents,
    // while bind links use global coordinates, with Y up and -Z forward.
    private static double[] PivotMatrix(Vector3 p) =>
        [1,0,0,0, 0,1,0,0, 0,0,1,0, p.X,p.Z,-p.Y,1];
}
