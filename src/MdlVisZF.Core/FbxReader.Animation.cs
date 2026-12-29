using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

internal static partial class FbxReader
{
    internal const long TicksPerMs=46_186_158;
    internal sealed class Animation
    {
        public List<MotionClip> Clips { get; }=[];
        private readonly Dictionary<(int,string),List<(int Time,Vector4 Value)>> _tracks=[];
        private int _remaining=500_000;

        public void Add(int bone,string tag,int start,int[] times,Vector4[] values,Vector4 identity)
        {
            if (values.All(v=>Vector4.DistanceSquared(v,identity)<1e-10f)) return;
            if (!_tracks.TryGetValue((bone,tag),out var keys)) _tracks.Add((bone,tag),keys=[]);
            int count=values.All(v=>Vector4.DistanceSquared(v,values[0])<1e-10f) ? 1 : times.Length;
            if ((_remaining-=count)<0) throw Bad("animation exceeds 500,000 MDX keys");
            for (int i=0;i<count;i++) keys.Add((start+times[i],values[i]));
        }

        public void Write(BinaryWriter writer,int bone)
        {
            foreach (var tag in new[]{"KGTR","KGRT","KGSC"})
            {
                if (!_tracks.TryGetValue((bone,tag),out var keys)) continue;
                writer.Write(Encoding.ASCII.GetBytes(tag)); writer.Write(keys.Count); writer.Write(1); writer.Write(-1);
                foreach (var (time,v) in keys)
                {
                    writer.Write(time); writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z);
                    if (tag=="KGRT") writer.Write(v.W);
                }
            }
        }
    }

    private sealed class Curve
    {
        public readonly long[] Times;
        private readonly double[] _values;
        public Curve(Node node)
        {
            Times=node.ArrayOf<long[]>("KeyTime");
            _values=node.ArrayOf<double[]>("KeyValueFloat");
            if (Times.Length==0 || Times.Length!=_values.Length) throw Bad("curve lengths");
            for (int i=0;i<Times.Length;i++)
                if (!float.IsFinite((float)_values[i]) || i>0 && Times[i]<=Times[i-1]) throw Bad("curve keys");
        }
        public float At(long tick)
        {
            int i=Array.BinarySearch(Times,tick);
            if (i>=0) return (float)_values[i];
            i=~i;
            if (i==0 || i==Times.Length) return (float)_values[i==0 ? 0 : i-1];
            double t=((double)tick-Times[i-1])/((double)Times[i]-Times[i-1]);
            return (float)(_values[i-1]*(1-t)+_values[i]*t);
        }
    }

    private sealed partial class Skeleton
    {
        public void ImportClips(Animation output,List<Node> objects,List<Node> connections,
            Dictionary<long,Node> models,ILookup<long,long> links,Matrix4x4 basis,List<RigNode> joints)
        {
            var children=connections.Where(c=>c.At(0) as string=="OO")
                .ToLookup(c=>Convert.ToInt64(c.At(2)),c=>Convert.ToInt64(c.At(1)));
            var properties=connections.Where(c=>c.At(0) as string=="OP").ToArray();
            var targets=properties.ToLookup(c=>Convert.ToInt64(c.At(1)));
            var sources=properties.ToLookup(c=>Convert.ToInt64(c.At(2)));
            var ids=objects.Where(o=>o.Tag is "AnimationLayer" or "AnimationCurveNode" or "AnimationCurve").ToDictionary(o=>o.Id);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int start=0; long work=2_000_000;
            foreach (var stack in objects.Where(o=>o.Tag=="AnimationStack"))
            {
                var layers=children[stack.Id].Where(id=>ids.GetValueOrDefault(id)?.Tag=="AnimationLayer").ToArray();
                if (layers.Length==0) continue;
                if (layers.Length!=1) throw Bad("multiple layers. Bake each action to one layer");
                var channels=new Dictionary<(long,string,int),Curve>();
                foreach (long group in children[layers[0]])
                {
                    if (ids.GetValueOrDefault(group)?.Tag!="AnimationCurveNode") continue;
                    foreach (var target in targets[group])
                    {
                        long model=Convert.ToInt64(target.At(2));
                        if (!models.ContainsKey(model) || target.At(3) is not string key ||
                            key is not ("Lcl Translation" or "Lcl Rotation" or "Lcl Scaling")) continue;
                        foreach (var source in sources[group])
                        {
                            int axis=source.At(3) switch { "d|X"=>0,"d|Y"=>1,"d|Z"=>2,_=>-1 };
                            if (axis<0 || !ids.TryGetValue(Convert.ToInt64(source.At(1)),out var curve)) continue;
                            if ((work-=curve.ArrayOf<long[]>("KeyTime").Length)<0 ||
                                !channels.TryAdd((model,key,axis),new Curve(curve))) throw Bad("duplicate or oversized animation curves");
                        }
                    }
                }
                if (channels.Count==0) continue;
                long begin=Convert.ToInt64(stack.Property("LocalStart")?.ElementAtOrDefault(4));
                long stop=stack.Property("LocalStop") is {Length:>=5} p ? Convert.ToInt64(p[4]) : channels.Values.Max(c=>c.Times[^1]);
                if (stop<=begin || (double)stop-begin>3_600_000d*TicksPerMs) throw Bad("clip duration");
                int duration=(int)Math.Round((stop-begin)/(double)TicksPerMs);
                if (duration<1 || start>int.MaxValue-duration-1000 || output.Clips.Count>=4096) throw Bad("clip range");
                string name=(stack.At(1) as string ?? "").Split('\0')[0].Split('|')[^1].Trim();
                if (name.Length==0) name=$"Clip {output.Clips.Count+1}";
                string stem=name;
                for (int n=2;!names.Add(name);n++) name=$"{stem} {n}";
                if (Encoding.UTF8.GetByteCount(name)>79 || name.Any(char.IsControl)) throw Bad("clip name");
                bool loop=Convert.ToInt32(stack.Property("MdlVisLoop")?.ElementAtOrDefault(4) ?? 1)!=0;
                var ticks=channels.Values.SelectMany(c=>c.Times).Where(t=>t>=begin && t<=stop)
                    .Append(begin).Append(stop).Distinct().Order().ToArray();
                var times=ticks.Select(t=>(int)Math.Round((t-begin)/(double)TicksPerMs)).ToArray();
                if (times.Distinct().Count()!=times.Length) throw Bad("sub-millisecond key spacing");
                if ((work-=(long)times.Length*joints.Count)<0)
                    throw Bad("animation sampling budget");
                foreach (var (fbxId,id) in _ids)
                {
                    var joint=joints[id];
                    var chain=new List<Node> { models[fbxId] };
                    long parent=links[fbxId].FirstOrDefault(models.ContainsKey);
                    while (parent!=0 && !_ids.ContainsKey(parent))
                    {
                        if (chain.Count>=32 || (work-=times.Length)<0) throw Bad("animated model hierarchy");
                        chain.Add(models[parent]);
                        parent=links[parent].FirstOrDefault(models.ContainsKey);
                    }
                    if (!_bind.TryGetValue(fbxId,out var rest) || !Matrix4x4.Invert(rest*basis,out var inverse))
                        throw Bad("animation bind transform");
                    var parentRest=parent==0 ? basis : _bind[parent]*basis;
                    var move=new Vector4[times.Length];
                    var rotate=new Vector4[times.Length];
                    var scale=new Vector4[times.Length];
                    for (int i=0;i<times.Length;i++)
                    {
                        var local=Matrix4x4.Identity;
                        foreach (var model in chain)
                            local*=Local(model,(key,v)=>{
                                for (int axis=0;axis<3;axis++)
                                    if (channels.TryGetValue((model.Id,key,axis),out var c)) v[axis]=c.At(ticks[i]);
                                return v;
                            });
                        // Remove the FBX rest frame, then express the delta about the MDX pivot.
                        var delta=inverse*local*parentRest;
                        if (!Matrix4x4.Decompose(delta,out var s,out var q,out _) || !float.IsFinite(s.LengthSquared()+q.LengthSquared()))
                            throw Bad($"non-decomposable animation on {joint.Name}");
                        var t=Vector3.Transform(joint.Pivot,delta)-joint.Pivot;
                        if (!float.IsFinite(t.LengthSquared())) throw Bad("animation translation");
                        move[i]=new(t,0);
                        scale[i]=new(s,0);
                        rotate[i]=new(q.X,q.Y,q.Z,q.W);
                        if (Vector4.Dot(rotate[i],i==0 ? Vector4.UnitW : rotate[i-1])<0) rotate[i]=-rotate[i];
                    }
                    output.Add(id,"KGTR",start,times,move,Vector4.Zero);
                    output.Add(id,"KGRT",start,times,rotate,Vector4.UnitW);
                    output.Add(id,"KGSC",start,times,scale,new(1,1,1,0));
                }
                output.Clips.Add(new(name,(uint)start,(uint)(start+duration),loop));
                start+=duration+1000;
            }
            if (output.Clips.Count==0) throw Bad("no baked animation. Use skeleton and weights for the rest pose");
        }
    }
}
