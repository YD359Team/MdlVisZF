using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // A balanced tree keeps automatic binding practical on rigs with many joints.
    // Ties (including coincident pivots) resolve to the lowest file-local ID.
    private sealed class PivotIndex
    {
        private readonly RigNode[] _nodes;

        public PivotIndex(RigNode[] bones)
        {
            _nodes = bones.DistinctBy(n => n.Pivot).ToArray();
            if (_nodes.Length == 0) throw new InvalidOperationException("Add a bone before binding.");
            Build(0,_nodes.Length,0);
        }

        private void Build(int lo, int hi, int axis)
        {
            if (hi-lo <= 1) return;
            Array.Sort(_nodes,lo,hi-lo,Comparer<RigNode>.Create((a,b) => a.Pivot[axis].CompareTo(b.Pivot[axis])));
            int mid = (lo+hi)/2;
            Build(lo,mid,(axis+1)%3);
            Build(mid+1,hi,(axis+1)%3);
        }

        public int Nearest(Vector3 point)
        {
            double best = double.PositiveInfinity;
            int id = -1;
            Search(0,_nodes.Length,0);
            if (id < 0) throw new InvalidOperationException("Invalid rest coordinates.");
            return id;

            void Search(int lo, int hi, int axis)
            {
                if (lo >= hi) return;
                int mid = (lo+hi)/2;
                var node = _nodes[mid];
                var p = node.Pivot;
                double x = (double)point.X-p.X, y = (double)point.Y-p.Y, z = (double)point.Z-p.Z;
                double distance = x*x+y*y+z*z;
                if (distance < best || distance == best && node.Id < id)
                {
                    best = distance;
                    id = node.Id;
                }
                double d = (double)point[axis]-p[axis];
                int next = (axis+1)%3;
                if (d < 0) Search(lo,mid,next);
                else Search(mid+1,hi,next);
                if (d*d > best) return;
                if (d < 0) Search(mid+1,hi,next);
                else Search(lo,mid,next);
            }
        }
    }

    public int BindNearest(int id, IEnumerable<int>? selection = null)
    {
        var mesh = Meshes[id];
        var keys = Selection(id,selection ?? Enumerable.Range(0,mesh.Positions.Length));
        var index = new PivotIndex(Bones().OrderBy(n => n.Id).ToArray());
        var offset = Offset(mesh);
        var targets = new Dictionary<int,int>();
        foreach (int i in keys)
        {
            int bone = index.Nearest(mesh.Positions.Span[i]+offset);
            if (mesh.Weight(i,bone) != 1) targets.Add(i,bone);
        }
        if (targets.Count > 0) ApplyWeights(id,targets.Keys.ToArray(),i => targets[i],100,null);
        return targets.Count;
    }
}
