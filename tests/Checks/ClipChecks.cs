using System.Numerics;
using MdlVisZF.Core;

internal static class ClipChecks
{
    internal static void Run()
    {
        byte[] source = [.. StarterModel.Cube(), .. "TEST"u8, 1,0,0,0,77];
        var doc = new ModelDocument(new MemoryStream(source));
        var spin = doc.Motion.Pose(1,400)[1];
        int copy = doc.AddClip("Jump",800,false,0);
        if (copy != 2 || doc.Motion.Pose(copy,400)[1].M43 != 8 || doc.Motion.Clips[copy].Loop)
            throw new Exception("Copy failed.");
        doc.EditClip(copy,"Прыжок",400,true);
        if (!doc.Motion.KeyTimes(copy).SequenceEqual(new[]{0,200,400})) throw new Exception("Retime failed.");
        var safe = doc.ExportGeometry();
        void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) when (doc.ExportGeometry().SequenceEqual(safe)) { return; }
            throw new Exception("Unsafe clip edit accepted.");
        }
        Reject(() => doc.EditClip(0,"Stand",2000,true));
        Reject(() => doc.EditClip(copy,"A",1,true));
        Reject(() => doc.AddClip("Stand",800));
        SelectedKey[] group = [new(PoseChannel.Move,0),new(PoseChannel.Move,200)];
        Reject(() => doc.ShiftKeys(0,copy,group,200));
        Reject(() => doc.ShiftKeys(0,copy,group,-1));
        Reject(() => doc.DuplicateKeys(0,copy,group,200));
        Reject(() => doc.DuplicateKeys(0,copy,group,201));
        doc.DuplicateKeys(0,copy,group,50);
        if (!doc.Motion.KeyTimes(copy).SequenceEqual(new[]{0,50,200,250,400}) ||
            doc.Motion.Pose(copy,250)[0].M43!=8) throw new Exception("Key copy failed.");
        doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(safe)) throw new Exception("Key copy undo failed.");
        doc.ShiftKeys(0,copy,group,50);
        if (!doc.Motion.KeyTimes(copy).SequenceEqual(new[]{50,250,400})) throw new Exception("Group shift failed.");
        doc.Undo();
        doc.DeleteKeys(0,copy,group);
        if (!doc.Motion.KeyTimes(copy).SequenceEqual(new[]{400})) throw new Exception("Group delete failed.");
        doc.Undo();
        var pose = doc.Motion.CopyPose(0,0,800);
        doc.PastePose(0,copy,100,pose);
        if (doc.Motion.Pose(copy,100)[0].M43 != 8) throw new Exception("Paste failed.");
        doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(safe)) throw new Exception("Pose undo failed.");
        doc.DeleteClip(0);
        var bytes = doc.ExportGeometry();
        var read = new ModelDocument(new MemoryStream(bytes));
        if (read.Motion.Clips.Count != 2 || read.Motion.Clips[1].Name != "Прыжок" ||
            read.Motion.Pose(0,400)[1] != spin || read.Motion.Pose(1,200)[1].M43 != 8 || bytes[^1] != 77)
            throw new Exception("Clip roundtrip failed.");
        while (doc.CanUndo) doc.Undo();
        if (doc.HasEdits || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Clip undo failed.");
        while (doc.CanRedo) doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Clip redo failed.");
        var empty = new ModelDocument(new MemoryStream(StarterModel.Empty()));
        empty.AddClip("Stand",1000);
        empty.SetKey(0,PoseChannel.Move,0,500,new Vector4(0,2,0,0));
        if (empty.Motion.Pose(0,500)[0].M42 != 2) throw new Exception("First clip failed.");
        empty.DeleteClip(0);
        if (empty.Motion.Clips.Count != 0) throw new Exception("Last clip failed.");
        var sample = new ModelDocument(new MemoryStream(StarterModel.Cube()));
        var imported = empty.ImportBoneClip(sample.Motion,0,"Imported");
        if (imported.Matched != 1 || empty.Motion.Pose(imported.Clip,800)[0].M43 != 8)
            throw new Exception("Named clip import failed.");
        var snapshot = empty.ExportGeometry();
        if (empty.PasteRigPose(sample.Motion,0,800,0,0) != 1 || empty.Motion.Pose(0,0)[0].M43 != 8)
            throw new Exception("Rig pose transfer failed.");
        empty.Undo();
        if (!empty.ExportGeometry().SequenceEqual(snapshot)) throw new Exception("Pose transfer undo failed.");
        var differentIds = new ModelDocument(new MemoryStream(StarterModel.Empty()));
        differentIds.EditBone(0,"Unrelated",-1,default);
        int named = differentIds.AddBone("Root",default);
        differentIds.ImportBoneClip(sample.Motion,0,"Imported");
        var mapped = differentIds.Motion.Pose(0,800);
        if (mapped[0].M43 != 0 || mapped[named].M43 != 8) throw new Exception("Mapped by foreign ID.");
        var destination = new ModelDocument(new MemoryStream(source));
        destination.EditBone(1,"Bone_Cube",0,new Vector3(0,0,16));
        sample.SetKey(1,PoseChannel.Move,0,800,new Vector4(2,0,0,0));
        var links = new RetargetMap(sample.Motion,destination.Motion);
        if (links.Count != 2 || links.Reason(1) != "Normalized" || links.Factor(1) != 1)
            throw new Exception("Normalized match failed.");
        try { links.Assign(1,0); throw new Exception("Duplicate link accepted."); }
        catch (InvalidOperationException) { }
        links.Assign(1,null);
        if (links.Count != 1 || links.IsUsed(1)) throw new Exception("Skip failed.");
        links.Assign(1,1);
        links.ScaleTranslations = true;
        if (links.Reason(1) != "Manual" || links.Factor(1) != 2 || links.Factor(0) != 1)
            throw new Exception("Proportional link failed.");
        var before = destination.ExportGeometry();
        var preview = destination.PreviewBoneClip(links,0,"Walk");
        var expected = preview.Pose(2,800)[1];
        if (expected.M41 != 4 || expected.M43 != 8 || !before.SequenceEqual(destination.ExportGeometry()))
            throw new Exception("Preview mismatch or changed document.");
        destination.ImportBoneClip(sample.Motion,0,"Walk",links);
        var reopened = new ModelDocument(new MemoryStream(destination.ExportGeometry()));
        if (reopened.Motion.Pose(2,800)[1] != expected) throw new Exception("Export differs from preview.");
        try { destination.ImportBoneClip(sample.Motion,0,"Run",links); throw new Exception("Stale links accepted."); }
        catch (InvalidOperationException) { }
        destination.Undo();
        if (!before.SequenceEqual(destination.ExportGeometry())) throw new Exception("Retarget undo failed.");
        Console.WriteLine("Verified retargeting, preview, export and undo.");
        var protectedDoc = new ModelDocument(new MemoryStream([..source,.. "EVTS"u8,4,0,0,0,.. "KEVT"u8]));
        protectedDoc.EditClip(0,"Idle",1600,false);
        try { protectedDoc.DeleteClip(0); throw new Exception("Unsafe deletion."); }
        catch (InvalidOperationException) { }
        if (protectedDoc.Motion.Clips[0].Name != "Idle") throw new Exception("Metadata edit failed.");
        Console.WriteLine("Clip creation, duplication, retiming, removal, pose paste and history passed.");
    }
}
