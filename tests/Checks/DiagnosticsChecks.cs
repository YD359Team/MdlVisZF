using MdlVisZF.Core;
using System.Numerics;
using System.Buffers.Binary;

internal static class DiagnosticsChecks
{
    internal static void Run()
    {
        byte[] source=[..StarterModel.Cube(),.."TEST"u8,1,0,0,0,71];
        var doc=new ModelDocument(new MemoryStream(source));
        var report=doc.DiagnoseBounds();
        if (report.Stored?.Min!=new Vector3(-24,-24,-16) || report.ClipsChecked!=2 ||
            BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(20))!=372) throw new Exception("MODL layout");
        doc.Translate(0,new(125,0,0));
        var moved=doc.ExportGeometry();
        if (doc.DiagnoseBounds().Candidates<4) throw new Exception("Missing bound failures");
        doc.SetExpandOnExport(true);
        var expanded=doc.ExportGeometry();
        var reopened=new ModelDocument(new MemoryStream(expanded));
        var fixedReport=reopened.DiagnoseBounds();
        // Stand Spin sweeps the translated cube across the negative X axis halfway through the clip.
        if (fixedReport.Candidates!=0 || fixedReport.Stored is not { } box || box.Max.X<141 ||
            box.Min.X> -140 || box.Max.Z<24 || box.Min.Z> -16 || expanded[^1]!=71)
            throw new Exception($"Expand-only repair {fixedReport}");
        doc.Undo();
        if (!moved.SequenceEqual(doc.ExportGeometry())) throw new Exception("Expansion undo");
        doc.Undo();
        foreach (var kind in new[]{ CollisionKind.Box,CollisionKind.Sphere })
        {
            doc.SetCollision(-1,kind,new(-2),new(2),7);
            var shape=doc.Collisions.Single();
            var bytes=doc.ExportGeometry();
            var check=new ModelDocument(new MemoryStream(bytes));
            if (check.Collisions.Single()!=shape) throw new Exception("CLID round trip");
            check.SetCollision(0,kind,new(-4),new(4),9);
            if (new ModelDocument(new MemoryStream(check.ExportGeometry())).Collisions.Single().A.X!=-4)
                throw new Exception("CLID edit");
            check.Undo();
            if (!check.ExportGeometry().SequenceEqual(bytes)) throw new Exception("CLID field undo");
            doc.AddParticle(default,-1,0);
            if (doc.Particles[0].Id==shape.Id) throw new Exception("Duplicate pivot ID");
            doc.Undo();
            doc.Undo();
            if (doc.HasEdits || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("CLID add undo");
            doc.Redo();
            if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("CLID redo");
            doc.Undo();
        }
        byte[] corrupt=[..source,.."CLID"u8,4,0,0,0,255,255,255,255];
        var bad=new ModelDocument(new MemoryStream(corrupt));
        if (bad.CollisionWarning==null || !bad.ExportGeometry().SequenceEqual(corrupt)) throw new Exception("Malformed CLID");
        byte[] legacy=[..source[..364],0,0,0,0,..source[364..]];
        BinaryPrimitives.WriteInt32LittleEndian(legacy.AsSpan(20),376);
        var old=new ModelDocument(new MemoryStream(legacy));
        if (old.DiagnoseBounds().Stored!=report.Stored || !legacy.SequenceEqual(old.ExportGeometry()))
            throw new Exception("Legacy MODL layout");
        Console.WriteLine("Diagnostics, extents and collision checks passed.");
    }
}
