using MdlVisZF.Core;
using System.Numerics;
using System.Buffers.Binary;

internal static class MotionChecks
{
    public static void Run()
    {
        byte[] bytes = StarterModel.Cube();
        using var file = new MemoryStream(bytes);
        var index = MdxIndex.Read(file);
        var rig = MdxMotion.Read(file, index);
        var doc = new ModelDocument(file);
        var mesh = doc.Meshes.Single();
        if (mesh.Indices.Length != 36 || mesh.UV.Length != 24 || rig.Nodes.Count != 2 ||
            rig.Clips.Count != 2 || rig.Nodes[1].Parent != 0 || rig.Nodes[0].Pivot.Z != -16)
            throw new Exception("Invalid starter model.");
        if (!rig.KeyTimes(0).SequenceEqual(new[] { 0, 800, 1600 }) ||
            !rig.KeyTimes(1).SequenceEqual(new[] { 0, 400, 800, 1200, 1600 }))
            throw new Exception("Timeline keys leaked between clips.");
        Vector3 p = mesh.Positions.Span[0];
        if (mesh.Deform(0, p, rig.Pose(0, 400)) != p + Vector3.UnitZ * 4 ||
            mesh.Deform(0, p, rig.Pose(0, 1600)) != p ||
            Vector3.Distance(mesh.Deform(0, p, rig.Pose(1, 400)), new(-p.Y, p.X, p.Z)) > 0.0001f ||
            !bytes.SequenceEqual(doc.ExportGeometry()))
            throw new Exception("Pose interpolation or bind pose preservation failed.");
        doc.Translate(0, Vector3.One);
        using var copy = new MemoryStream(doc.ExportGeometry());
        if (MdxMotion.Read(copy, MdxIndex.Read(copy)).Clips[1].Name != "Stand Spin")
            throw new Exception("Export damaged animation.");
        int bone = (int)index.Chunks.Single(c => c.Tag == "BONE").DataOffset;
        void Reject(int offset, int value)
        {
            var bad = bytes.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(offset), value);
            try { MdxMotion.Read(new MemoryStream(bad), index); }
            catch (InvalidDataException) { return; }
            throw new Exception("Accepted malformed motion.");
        }
        Reject(bone, 95);
        Reject(bone + 88, 1);
        Reject(bone + 100, int.MaxValue);
        KeyOrder(bytes,rig);
        Console.WriteLine("Starter cube, pose inheritance, looping, rotation, export and malformed rig checks passed.");
    }

    private static void KeyOrder(byte[] bytes, MdxMotion baseline)
    {
        int p = bytes.AsSpan().IndexOf("KGTR"u8)+16;
        var raw = bytes.ToArray();
        bytes.AsSpan(p+16,16).CopyTo(raw.AsSpan(p));
        bytes.AsSpan(p,16).CopyTo(raw.AsSpan(p+16));
        var doc = new ModelDocument(new MemoryStream(raw));
        if (doc.Motion.DiagnoseKeyOrder().Single() is not { Node: 0, Channel: "KGTR", Unordered: true, RepeatedTimes: 0 }
            || doc.Motion.Pose(0,400)[1] != baseline.Pose(0,400)[1]
            || !doc.Motion.KeyTimes(0).SequenceEqual(baseline.KeyTimes(0)) || !doc.ExportGeometry().SequenceEqual(raw))
            throw new Exception("Unordered preview or raw key preservation");
        void ReadOnly(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) when (!doc.CanUndo) { return; }
            throw new Exception("Implicit reordering or partial edit");
        }
        ReadOnly(()=>doc.SetKey(0,PoseChannel.Move,0,400,Vector4.One));
        ReadOnly(()=>doc.DeleteClip(0));
        ReadOnly(()=>doc.Motion.BeginCurveEdit(0,PoseChannel.Move,0));
        ReadOnly(()=>doc.ImportBoneClip(baseline,0,"Imported"));
        doc.SetKey(0,PoseChannel.Scale,0,400,new Vector4(2,2,2,0));
        var edited = doc.ExportGeometry();
        if (!edited.AsSpan(p-16,64).SequenceEqual(raw.AsSpan(p-16,64)) ||
            new ModelDocument(new MemoryStream(edited)).Motion.LocalValue(0,PoseChannel.Scale,0,400).X != 2)
            throw new Exception("Editing scale rewrote translation");
        doc.Undo();
        doc.SortAnimationKeys();
        doc.SortAnimationKeys();
        if (doc.Motion.DiagnoseKeyOrder().Count != 0 || !doc.ExportGeometry().SequenceEqual(bytes))
            throw new Exception("Explicit stable sort");
        doc.Undo();
        if (doc.CanUndo || !doc.ExportGeometry().SequenceEqual(raw)) throw new Exception("Sort undo");
        doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Sort redo");

        // Two keys at 800 ms with different translations. Exact ties use the last key.
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(p+32),800);
        doc = new ModelDocument(new MemoryStream(raw));
        if (doc.Motion.DiagnoseKeyOrder().Single() is not { FirstRepeat: 800, RepeatedTimes: 1, Conflicts: 1 }
            || doc.Motion.Pose(0,800)[0].Translation.Z != 0)
            throw new Exception("Conflicting repeat preview");
        doc.SortAnimationKeys();
        var sorted = doc.ExportGeometry();
        if (!sorted.AsSpan(p,32).SequenceEqual(bytes.AsSpan(p,32)) ||
            !sorted.AsSpan(p+32,16).SequenceEqual(raw.AsSpan(p+32,16)) ||
            new ModelDocument(new MemoryStream(sorted)).Motion.DiagnoseKeyOrder().Single() is not { Unordered: false, Conflicts: 1 })
            throw new Exception("Sorting discarded or reordered equal-time keys");
        Console.WriteLine("Verified unordered animation playback, guarded edits, stable repair and exact undo.");
    }
}
