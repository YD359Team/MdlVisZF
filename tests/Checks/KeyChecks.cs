using MdlVisZF.Core;
using System.Numerics;

internal static class KeyChecks
{
    internal static void Run()
    {
        byte[] source = [.. StarterModel.Cube(), .. "TEST"u8, 1,0,0,0,77];
        var doc = new ModelDocument(new MemoryStream(source));
        void Reject(Action action)
        {
            var bytes = doc.ExportGeometry();
            try { action(); }
            catch (InvalidOperationException) when (doc.ExportGeometry().SequenceEqual(bytes)) { return; }
            throw new Exception("Invalid key operation changed document.");
        }
        var curve = doc.Motion.BeginCurveEdit(0, PoseChannel.Move, 0);
        if (curve.Count != 3 || curve.TimeAt(1) != 800 || curve.Sample(400).Z != 4 ||
            doc.ApplyCurve(curve) || doc.CanUndo) throw new Exception("Unchanged graph added history.");
        RotationCurveChecks.Run(source);
        Reject(() => curve.AdjustValues([0,5], 0, 4, true));
        Reject(() => curve.AdjustValues([1], 0, float.PositiveInfinity, true));
        if (curve.ValueAt(0).X != 0) throw new Exception("Partial numeric offset.");
        curve.AdjustValues([0,1,1], 0, 3, true);
        if (curve.ValueAt(1).X != 3 || curve.ValueAt(2).X != 0) throw new Exception("Incorrect numeric offset.");
        Reject(() => curve.SetValue(1, 0, float.NaN));
        Reject(() => curve.Insert(1601));
        int middle = curve.Insert(400);
        if (curve.Insert(400) != middle || curve.Count != 4 || curve.ValueAt(middle) != new Vector4(3,0,4,0))
            throw new Exception("Insertion failed to sample the edited curve.");
        curve.SetValue(middle, 1, -6);
        if (curve.Sample(200) != new Vector4(3,-3,2,0) || !doc.ExportGeometry().SequenceEqual(source))
            throw new Exception("The graph draft leaked into the document.");
        if (!doc.ApplyCurve(curve)) throw new Exception("Missing graph change.");
        var edited = doc.ExportGeometry();
        Reject(() => doc.ApplyCurve(curve));
        var loaded = new ModelDocument(new MemoryStream(edited)).Motion;
        if (loaded.LocalValue(0,PoseChannel.Move,0,200) != curve.Sample(200) || edited[^1] != 77 ||
            loaded.LocalValue(0,PoseChannel.Move,0,800) != new Vector4(3,0,8,0))
            throw new Exception("Graph export did not preserve the preview.");
        doc.Undo();
        if (doc.CanUndo || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Graph undo was not atomic.");
        doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(edited)) throw new Exception("Graph redo changed bytes.");
        doc.Undo();
        var scale = doc.Motion.BeginCurveEdit(1, PoseChannel.Scale, 1);
        scale.SetValue(scale.Insert(1600), 2, 2);
        doc.ApplyCurve(scale);
        if (doc.Motion.LocalValue(1, PoseChannel.Scale, 1, 1600) != new Vector4(1,1,2,0))
            throw new Exception("Wrong defaults or absolute time when creating a scale curve.");
        doc.Undo();
        var step = source.ToArray();
        step.AsSpan(step.AsSpan().IndexOf("KGTR"u8)+8,4).Clear();
        doc = new ModelDocument(new MemoryStream(step));
        var hold = doc.Motion.BeginCurveEdit(0, PoseChannel.Move, 1);
        hold.SetValue(hold.Insert(0), 2, 5);
        hold.SetValue(hold.Insert(1000), 2, 20);
        doc.ApplyCurve(hold);
        var firstClip = doc.Motion.BeginCurveEdit(0, PoseChannel.Move, 0);
        firstClip.SetValue(1, 2, -2);
        doc.ApplyCurve(firstClip);
        if (doc.Motion.LocalValue(0,PoseChannel.Move,1,999).Z != 5 ||
            doc.Motion.LocalValue(0,PoseChannel.Move,1,1000).Z != 20 ||
            doc.Motion.LocalValue(0,PoseChannel.Move,0,800).Z != -2 ||
            doc.Motion.LocalValue(0,PoseChannel.Move,0,799).Z != 0)
            throw new Exception("Graph changed interpolation or a neighboring clip.");
        doc = new ModelDocument(new MemoryStream(source));
        Console.WriteLine("Verified multi-key graph drafts, clip isolation, interpolation and atomic undo.");
        var sample = doc.Motion.Pose(0,800,false,new PoseOverride(0,PoseChannel.Move,new(5,2,4,0)));
        if (sample[1].Translation != new Vector3(5,2,4) || doc.Motion.Pose(0,800)[1].M43 != 8 ||
            doc.HasEdits || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Parent preview leaked.");
        var rotated = doc.Motion.Pose(0,800,false,new PoseOverride(1,PoseChannel.Rotate,new(0,0,1,0)));
        var scaled = doc.Motion.Pose(0,800,false,new PoseOverride(1,PoseChannel.Scale,new(2,3,4,0)));
        if (rotated[1].M11 != -1 || rotated[1].M43 != 8 || scaled[1].M22 != 3 || scaled[1].M43 != 8)
            throw new Exception("Preview lost parent or channel.");
        var spin = doc.Motion.Pose(1,400)[1];
        doc.SetKey(0, PoseChannel.Move, 0, 800, new(0,0,12,0));
        if (doc.Motion.Pose(0,400)[0].M43 != 6) throw new Exception("Interpolation after replacement failed.");
        doc.SetKey(1, PoseChannel.Rotate, 0, 400, new(0,0,2,0));
        doc.SetKey(1, PoseChannel.Scale, 1, 1600, new(2,2,2,0));
        doc.SetKey(1, PoseChannel.Scale, 1, 0, new(1,1,1,0));
        doc.MoveKey(1, PoseChannel.Scale, 1, 1600, 1200);
        Reject(() => doc.MoveKey(1, PoseChannel.Scale, 1, 1200, 0));
        Reject(() => doc.RemoveKey(1, PoseChannel.Scale, 1, 1600));
        Reject(() => doc.SetKey(1, PoseChannel.Move, 1, 1601, default));
        Reject(() => doc.SetKey(1, PoseChannel.Rotate, 1, 0, default));
        Reject(() => doc.SetKey(1, PoseChannel.Scale, 1, 0, new(float.NaN)));
        doc.RemoveKey(1, PoseChannel.Scale, 1, 1200);
        doc.RemoveKey(1, PoseChannel.Scale, 1, 0);
        int child = doc.AddBone("Hat", default, 1);
        doc.SetKey(child, PoseChannel.Move, 1, 500, new(2,0,0,0));
        doc.EditBone(child,"Hat2",0,default);
        var bytes = doc.ExportGeometry();
        var motion = new ModelDocument(new MemoryStream(bytes)).Motion;
        if (bytes[^1] != 77 || motion.Pose(1,400)[1] != spin || motion.Pose(0,400)[1].M11 != -1 ||
            motion.Pose(1,500)[child].M41 != 2 || !motion.LocalKeys(child,PoseChannel.Move,1).SequenceEqual(new[]{500}) ||
            motion.LocalKeys(1,PoseChannel.Scale,1).Length != 0) throw new Exception("Key roundtrip failed.");
        while (doc.CanUndo) doc.Undo();
        if (doc.HasEdits || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Key undo failed.");
        while (doc.CanRedo) doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Key redo failed.");
        var global = source.ToArray();
        int offset = global.AsSpan().IndexOf("KGTR"u8);
        global.AsSpan(offset+12,4).Clear();
        doc = new ModelDocument(new MemoryStream(global));
        Reject(() => doc.RemoveKey(0, PoseChannel.Move, 0, 800));
        Console.WriteLine("Pose keys, retiming, interpolation, clip isolation and byte-exact history passed.");
    }
}
