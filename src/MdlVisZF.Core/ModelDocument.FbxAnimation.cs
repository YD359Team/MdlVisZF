using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class MdxMotion
{
    internal bool HasFbxChannel(int bone,string tag) => _tracks[bone].Any(t=>t.Tag==tag);

    internal Vector3 FbxValue(int bone,MotionClip clip,int ms,string tag,Vector3 offset,Vector3 previous)
    {
        var track=_tracks[bone].Find(t=>t.Tag==tag);
        Vector4 v=track?.Sample(clip,ms,_durations,tag=="KGSC" ? Vector4.One : Vector4.Zero)
            ?? (tag=="KGSC" ? Vector4.One : Vector4.Zero);
        if (!float.IsFinite(v.LengthSquared())) throw new InvalidDataException("Invalid transform in "+clip.Name);
        if (tag=="KGTR") return new(v.X+offset.X,v.Z+offset.Z,-v.Y-offset.Y);
        if (tag=="KGSC") return new(v.X,v.Z,v.Y);

        Quaternion q=Rotation(v);
        var m=Matrix4x4.CreateFromQuaternion(new(q.X,q.Z,-q.Y,q.W));
        float cy=MathF.Sqrt(m.M11*m.M11+m.M12*m.M12);
        var r=new Vector3(cy>1e-5f ? MathF.Atan2(m.M23,m.M33) : MathF.Atan2(-m.M32,m.M22),
            MathF.Atan2(-m.M13,cy),cy>1e-5f ? MathF.Atan2(m.M12,m.M11) : 0)*(180/MathF.PI);
        // Both XYZ representations describe the same orientation. Keep the one
        // nearest to the previous sample so a full turn survives Euler wrapping.
        Vector3 Near(Vector3 angles)
        {
            for (int i=0;i<3;i++) angles[i]+=360*MathF.Round((previous[i]-angles[i])/360);
            return angles;
        }
        var a=Near(r);
        var b=Near(new(r.X+180,180-r.Y,r.Z+180));
        return Vector3.DistanceSquared(a,previous)<=Vector3.DistanceSquared(b,previous) ? a : b;
    }
}

public sealed partial class ModelDocument
{
    private delegate void FbxNode(string tag,Action? children,params object[] values);

    private void WriteActions(FbxNode node,List<object[]> links,Dictionary<int,RigNode> joints)
    {
        if (Motion.Clips.Count==0) throw new InvalidOperationException("Create a clip or export the rest skeleton.");
        long next=6_000_000_000L;
        const long ticks=FbxReader.TicksPerMs;
        int budget=1_800_000;
        for (int clipIndex=0;clipIndex<Motion.Clips.Count;clipIndex++)
        {
            var clip=Motion.Clips[clipIndex];
            long length=(long)clip.End-clip.Start;
            if (length is <1 or >3_600_000 || clip.End>int.MaxValue) throw new InvalidDataException("Unsupported clip range.");
            int duration=(int)length;
            var samples=new SortedSet<int>(Motion.KeyTimes(clipIndex)) {0,duration};
            for (int frame=1;frame*1000<duration*30;frame++) samples.Add((frame*1000+15)/30);
            if ((long)samples.Count*joints.Count>budget) throw new InvalidOperationException("Too many FBX animation samples.");
            budget-=samples.Count*joints.Count;
            int[] times=samples.ToArray();
            long[] keyTimes=times.Select(t=>t*ticks).ToArray();
            long stack=next++,layer=next++;
            node("AnimationStack",()=>node("Properties70",()=>{
                node("P",null,"LocalStart","KTime","Time","",0L);
                node("P",null,"LocalStop","KTime","Time","",duration*ticks);
                node("P",null,"ReferenceStart","KTime","Time","",0L);
                node("P",null,"ReferenceStop","KTime","Time","",duration*ticks);
                node("P",null,"MdlVisLoop","int","Integer","U",clip.Loop?1:0);
            }),stack,clip.Name+"\0\u0001AnimStack","");
            node("AnimationLayer",null,layer,"BaseLayer\0\u0001AnimLayer","");
            links.Add(["OO",layer,stack]);
            bool any=false;
            int lastId=joints.Values.Last().Id;
            foreach (var joint in joints.Values)
            {
                var offset=joint.Pivot-(joints.GetValueOrDefault(joint.Parent)?.Pivot ?? default);
                foreach (var (tag,property,label) in new[]{("KGTR","Lcl Translation","T"),("KGRT","Lcl Rotation","R"),("KGSC","Lcl Scaling","S")})
                {
                    // Blender retains the last pose of bones absent from the next action.
                    // Give channels used by any clip an explicit rest value in inactive clips.
                    if (!Motion.HasFbxChannel(joint.Id,tag) && (any || joint.Id!=lastId || tag!="KGSC")) continue;
                    var values=new Vector3[times.Length];
                    Vector3 last=default;
                    for (int i=0;i<times.Length;i++)
                        values[i]=last=Motion.FbxValue(joint.Id,clip,times[i],tag,offset,last);
                    Vector3 rest=tag=="KGTR" ? new(offset.X,offset.Z,-offset.Y) : tag=="KGSC" ? Vector3.One : default;
                    var curveTimes=keyTimes;
                    if (values.Length>2 && values.All(v=>v==values[0]))
                    {
                        values=[values[0],values[^1]];
                        curveTimes=[keyTimes[0],keyTimes[^1]];
                    }
                    any=true;
                    long group=next++;
                    node("AnimationCurveNode",()=>node("Properties70",()=>{
                        for (int axis=0;axis<3;axis++)
                            node("P",null,"d|"+"XYZ"[axis],"Number","","A",(double)rest[axis]);
                    }),group,label+"\0\u0001AnimCurveNode","");
                    links.Add(["OO",group,layer]);
                    links.Add(["OP",group,JointId(joint.Id),property]);
                    for (int axis=0;axis<3;axis++)
                    {
                        if ((budget-=values.Length+35)<0) throw new InvalidOperationException("Too many FBX curves.");
                        long curve=next++;
                        node("AnimationCurve",()=>{
                            node("Default",null,(double)values[0][axis]);
                            node("KeyVer",null,4008);
                            node("KeyTime",null,curveTimes);
                            node("KeyValueFloat",null,values.Select(v=>v[axis]).ToArray());
                            node("KeyAttrFlags",null,new int[]{4});
                            node("KeyAttrDataFloat",null,new float[4]);
                            node("KeyAttrRefCount",null,new int[]{times.Length});
                        },curve,"\0\u0001AnimCurve","");
                        links.Add(["OP",curve,group,"d|"+"XYZ"[axis]]);
                    }
                }
            }
        }
    }
}
