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
