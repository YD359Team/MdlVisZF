using MdlVisZF.Core;
using System.Numerics;

internal static class RotationCurveChecks
{
    internal static void Run(byte[] source)
    {
        static void Near(float actual, float expected)
        {
            if (!float.IsFinite(actual) || Math.Abs(actual-expected) > .002f)
                throw new Exception($"Expected {expected} degrees, got {actual}.");
        }
        static Vector4 Xyz(float x, float y, float z)
        {
            const float radians = MathF.PI/180;
            var m = Matrix4x4.CreateRotationX(x*radians)*Matrix4x4.CreateRotationY(y*radians)*
                Matrix4x4.CreateRotationZ(z*radians);
            var q = Quaternion.CreateFromRotationMatrix(m);
            return new(q.X,q.Y,q.Z,q.W);
        }
        static void SameOrientation(Vector4 a, Vector4 b)
        {
            if (Math.Abs(a.LengthSquared()-1) > 1e-5f || !(Math.Abs(Vector4.Dot(a,b)) > .999999f))
                throw new Exception("Rotation graph disagrees with MDX playback.");
        }

        var doc = new ModelDocument(new MemoryStream(source));
        var spin = doc.Motion.BeginCurveEdit(1,PoseChannel.Rotate,1);
        for (int i=0; i<=1600; i+=100) Near(spin.Sample(i).Z,i*360/1600f);
        Near(doc.Motion.LocalCurve(1,PoseChannel.Rotate,1,2)(1200),270);
        var saved = spin.ValueAt(3);
        spin.SetValue(3,2,300);
        spin.SetValue(3,2,saved.Z);
        if (doc.ApplyCurve(spin) || doc.CanUndo) throw new Exception("Cancelled rotation lost the original sign.");
        spin.AdjustValues([1,2,3],2,10,true);
        Near(spin.Sample(600).Z,145);
        Near(spin.ValueAt(3).Z,280);
        int middle = spin.Insert(600);
        spin.AdjustValues([middle],0,15,false);
        spin.SetValue(middle,1,-20);
        if (!doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Rotation draft leaked.");
        doc.ApplyCurve(spin);
        var bytes = doc.ExportGeometry();
        var motion = new ModelDocument(new MemoryStream(bytes)).Motion;
        SameOrientation(motion.LocalValue(1,PoseChannel.Rotate,1,600),Xyz(15,-20,145));
        foreach (int ms in new[]{0,75,400,517,600,717,800,911,1200,1550,1600})
        {
            var v = spin.Sample(ms);
            SameOrientation(motion.LocalValue(1,PoseChannel.Rotate,1,ms),Xyz(v.X,v.Y,v.Z));
        }
        int start = source.AsSpan().IndexOf("KGRT"u8)+16;
        int now = bytes.AsSpan().IndexOf("KGRT"u8)+16;
        if (!bytes.AsSpan(now,20).SequenceEqual(source.AsSpan(start,20)) ||
            !bytes.AsSpan(now+100,20).SequenceEqual(source.AsSpan(start+80,20)))
            throw new Exception("An unselected rotation key was re-encoded.");
        doc.Undo();
        if (doc.CanUndo || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Rotation undo failed.");
        doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Rotation redo failed.");
        doc.Undo();

        var empty = doc.Motion.BeginCurveEdit(0,PoseChannel.Rotate,0);
        if (empty.Sample(200) != default) throw new Exception("Rotation fallback should be the identity.");
        empty.SetValue(empty.Insert(200),2,90);
        doc.ApplyCurve(empty);
        SameOrientation(doc.Motion.LocalValue(0,PoseChannel.Rotate,0,200),Xyz(0,0,90));
        doc.Undo();

        doc.SetKey(0,PoseChannel.Rotate,0,0,Xyz(30,75,20));
        doc.SetKey(0,PoseChannel.Rotate,0,500,-Xyz(30,90,20));
        doc.SetKey(0,PoseChannel.Rotate,0,1000,Xyz(30,105,20));
        var pole = doc.Motion.BeginCurveEdit(0,PoseChannel.Rotate,0);
        for (int i=0;i<3;i++)
        {
            Near(pole.ValueAt(i).X,30);
            Near(pole.ValueAt(i).Y,75+15*i);
            Near(pole.ValueAt(i).Z,20);
        }
        doc.SetKey(0,PoseChannel.Rotate,1,0,Xyz(0,0,170));
        doc.SetKey(0,PoseChannel.Rotate,1,500,-Xyz(0,0,-170));
        var wrapped = doc.Motion.BeginCurveEdit(0,PoseChannel.Rotate,1);
        Near(wrapped.ValueAt(1).Z,190);
        Near(wrapped.Sample(250).Z,180);
        Console.WriteLine("Verified rotation graph, full spin, sign changes, gimbal pole, group offset and byte-exact history.");
    }
}
