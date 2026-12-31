using System.Buffers.Binary;
using MdlVisZF.Core;

internal static class BindingChecks
{
    internal static void Run(byte[] fixture,int bone)
    {
        static ModelDocument Read(byte[] data) => new(new MemoryStream(data,false));
        static void Expect(BindingReport report,BindingProblem problem,int evidence,params int[] rows)
        {
            var group = report.Findings.Single(f=>f.Geoset==0 && f.Problem==problem);
            if (group.Evidence!=evidence || !group.Vertices.SequenceEqual(rows))
                throw new Exception($"Unexpected {problem} evidence or selected rows.");
        }
        var doc = Read(fixture);
        var report = doc.DiagnoseBindings();
        if (report.BoneCount!=2 || report.SkeletonWarning!=null || report.AffectedVertices!=doc.Meshes.Count*6 ||
            report.Findings.Count!=doc.Meshes.Count || report.Findings.Any(f=>f.Problem!=BindingProblem.MissingNode) ||
            report.Findings[^1].LevelOfDetail!=doc.Meshes[^1].LevelOfDetail || doc.CanUndo || doc.HasEdits ||
            !fixture.SequenceEqual(doc.ExportGeometry())) throw new Exception("Incomplete or destructive binding scan.");
        for (int i=0;i<doc.Meshes.Count;i++) doc.BindMesh(i,bone);
        var valid = doc.ExportGeometry();
        if (doc.DiagnoseBindings().AffectedVertices!=0 || Read(valid).DiagnoseBindings().AffectedVertices!=0)
            throw new Exception("Binding report ignored edits or reload.");

        if (!doc.Meshes[0].HasSkin)
        {
            var classic = valid.ToArray();
            int group = classic.AsSpan().IndexOf("GNDX"u8)+8;
            classic[group+3]=17;
            var bad = Read(classic);
            Expect(bad.DiagnoseBindings(),BindingProblem.InvalidGroup,17,3);
            bad.BindVertices(0,[3],bone);
            if (!bad.ExportGeometry().SequenceEqual(valid)) throw new Exception("Classic repair changed other data.");
            bad.Undo();
            if (!bad.ExportGeometry().SequenceEqual(classic)) throw new Exception("Classic repair undo.");
            var collision = classic.ToArray();
            collision[group+4]=1;
            var alias = Read(collision);
            try { alias.BindVertices(0,[3],bone+1); throw new Exception("Repaired another vertex implicitly."); }
            catch (InvalidOperationException) when (!alias.HasEdits && alias.ExportGeometry().SequenceEqual(collision)) { }
            alias.BindVertices(0,[3,4],bone+1);
            if (Read(alias.ExportGeometry()).DiagnoseBindings().AffectedVertices!=0) throw new Exception("Group repair failed.");
            int node = classic.AsSpan().IndexOf("MATS"u8)+8;
            BinaryPrimitives.WriteInt32LittleEndian(classic.AsSpan(node),70000);
            Expect(Read(classic).DiagnoseBindings(),BindingProblem.MissingNode,70000,0,1,2,4,5);
            var brokenRig = valid.ToArray();
            int parent = brokenRig.AsSpan().IndexOf("BONE"u8)+8+88;
            BinaryPrimitives.WriteInt32LittleEndian(brokenRig.AsSpan(parent),bone);
            var incomplete = Read(brokenRig).DiagnoseBindings();
            if (incomplete.SkeletonWarning==null || incomplete.AffectedVertices!=0)
                throw new Exception("An unreadable skeleton was reported as missing nodes.");
            Console.WriteLine("Verified Classic binding diagnostics, matrix groups and unreadable rigs.");
            return;
        }

        int start = valid.AsSpan().IndexOf("SKIN"u8)+8;
        int stride = bone>255 ? 2 : 1;
        var data = valid.ToArray();
        void Put(int v,int slot,int value)
        {
            int p = start+(8*v+slot)*stride;
            if (stride==2) BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(p),(ushort)value);
            else data[p]=(byte)value;
        }
        Put(0,4,0); // zero total
        Put(1,0,bone+30);
        Put(1,4,20); // a missing node takes precedence over normalization
        Put(2,4,63);
        Put(3,1,bone);
        Put(3,4,80);
        Put(3,5,175);
        Put(4,1,bone+40); // ignored slot
        Put(5,4,117);
        doc = Read(data);
        report = doc.DiagnoseBindings();
        Expect(report,BindingProblem.Unweighted,0,0);
        Expect(report,BindingProblem.MissingNode,bone+30,1);
        Expect(report,BindingProblem.WeightTotal,63,2,5);
        Expect(report,BindingProblem.DuplicateInfluence,bone,3);
        if (report.AffectedVertices!=5 || doc.HasEdits) throw new Exception("Counted an inactive or repeated slot.");
        foreach (var f in report.Findings)
        {
            if (f.Problem is BindingProblem.WeightTotal or BindingProblem.DuplicateInfluence)
                doc.NormalizeSkin(f.Geoset,f.Vertices);
            else doc.BindVertices(f.Geoset,f.Vertices,bone);
        }
        var fixedBytes = doc.ExportGeometry();
        if (Read(fixedBytes).DiagnoseBindings().AffectedVertices!=0) throw new Exception("Binding repairs did not persist.");
        while (doc.CanUndo) doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(data) || doc.DiagnoseBindings().AffectedVertices!=5 || !doc.CanRedo)
            throw new Exception("Binding checks mutated undo or redo state.");
        while (doc.CanRedo) doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(fixedBytes)) throw new Exception("Repair redo failed.");

        var truncated = valid.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(truncated.AsSpan(start-4),40);
        var partial = Read(truncated);
        Expect(partial.DiagnoseBindings(),BindingProblem.IncompleteSkin,40,0,1,2,3,4,5);
        try { partial.ExportRiggedFbx(); throw new Exception("Rigged FBX accepted partial SKIN."); }
        catch (InvalidDataException ex) when (ex.Message.Contains("G0") && ex.Message.Contains("SKIN")) { }
        Console.WriteLine($"Verified SKIN diagnostics for bone {bone}, targeted repairs, export and history.");
    }
}
