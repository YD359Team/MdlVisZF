using MdlVisZF.Core;
using System.Numerics;

internal static class SkeletonChecks
{
    internal static void Run()
    {
        byte[] source = [.. StarterModel.Cube(), .. "ZZZZ"u8, 1,0,0,0,77];
        var doc = new ModelDocument(new MemoryStream(source));
        var originalPose = doc.Motion.Pose(1,400);
        int hand = doc.AddBone("Hand", new(1,2,3), 1);
        int tip = doc.AddBone("Tip", new(2,3,4), hand);
        void Reject(Action action)
        {
            var before = doc.ExportGeometry();
            try { action(); }
            catch (InvalidOperationException)
            {
                if (before.SequenceEqual(doc.ExportGeometry())) return;
            }
            throw new Exception("Invalid hierarchy edit accepted or changed state.");
        }
        Reject(() => doc.EditBone(1,"Cube",tip,default));
        Reject(() => doc.EditBone(hand,"Hand",hand,default));
        Reject(() => doc.AddBone("hand",default));
        Reject(() => doc.AddBone(new string('a',80),default));
        Reject(() => doc.AddBone("Invalid",new(float.NaN,0,0)));
        Reject(() => doc.AddBone("Invalid",default,12345));
        doc.EditBone(hand,"Кисть",0,new(12,13,14));
        doc.BindMesh(0,tip);
        var saved = doc.ExportGeometry();
        var reopened = new ModelDocument(new MemoryStream(saved));
        if (saved[^1] != 77 || reopened.Motion.Nodes.Count != 4 ||
            !reopened.Motion.Nodes.Contains(new RigNode("Кисть",hand,0,new(12,13,14),false)) ||
            reopened.Meshes[0].Weight(0,tip) != 1 || reopened.Motion.Pose(1,400)[1] != originalPose[1] ||
            reopened.Motion.Pose(1,400)[tip] != originalPose[0]) throw new Exception("Hierarchy roundtrip failed.");
        doc.EditBone(1,"Spinner",hand,new(3,2,1));
        doc.DeleteMesh(0);
        if (new ModelDocument(new MemoryStream(doc.ExportGeometry())).Motion.Nodes.Single(n => n.Id == 1).Parent != hand)
            throw new Exception("Deletion lost hierarchy.");
        while (doc.CanUndo) doc.Undo();
        if (doc.HasEdits || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Hierarchy undo failed.");
        for (int i = 0; i < 4; i++) doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(saved)) throw new Exception("Hierarchy redo failed.");
        Console.WriteLine("Bone creation, pivot edits, parenting, cycle rejection, binding and animation preservation passed.");
    }
}
