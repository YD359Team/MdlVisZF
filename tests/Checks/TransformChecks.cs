using MdlVisZF.Core;
using System.Numerics;

internal static class TransformChecks
{
    internal static void Run()
    {
        byte[] cube = StarterModel.Cube();
        var doc = new ModelDocument(new MemoryStream(cube));
        var edit = doc.BeginTransform(0);
        if (edit.Pivot != Vector3.Zero) throw new Exception("Unexpected cube pivot.");
        for (int i = 0; i < 50; i++)
            edit.Preview(Vector3.UnitX * i, Quaternion.Identity, Vector3.One);
        if (doc.HasEdits || doc.CanUndo || !cube.SequenceEqual(doc.ExportGeometry()))
            throw new Exception("Preview leaked into history.");
        edit.Preview(Vector3.UnitY, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI/2), new(2,1,1));
        if (!doc.ApplyTransform(edit)) throw new Exception("Transform not recorded.");
        var copy = doc.ExportGeometry();
        var changed = new ModelDocument(new MemoryStream(copy));
        for (int i = 0; i < 24; i++)
        {
            var p = doc.Original[0].Positions.Span[i];
            if (Vector3.Distance(changed.Meshes[0].Positions.Span[i], new(-p.Y,2*p.X+1,p.Z)) > .0001f)
                throw new Exception("Incorrect exported rotation.");
        }
        try { doc.ApplyTransform(edit); throw new Exception("Stale transform accepted."); }
        catch (InvalidOperationException) { }
        doc.Undo();
        if (doc.CanUndo || !cube.SequenceEqual(doc.ExportGeometry())) throw new Exception("Undo failed.");
        doc.Redo();
        if (!copy.SequenceEqual(doc.ExportGeometry())) throw new Exception("Redo failed.");
        doc.Translate(0, new(10,20,30));
        var subset = doc.BeginTransform(0, [0,1,1]);
        var old = doc.Meshes[0].Positions;
        if (subset.Preview(default, Quaternion.Identity, new(float.PositiveInfinity)))
            throw new Exception("Nonfinite preview accepted.");
        subset.Preview(Vector3.UnitX, Quaternion.Identity, Vector3.One);
        doc.ApplyTransform(subset);
        var result = new ModelDocument(new MemoryStream(doc.ExportGeometry()));
        for (int i = 0; i < 24; i++)
            if (result.Meshes[0].Positions.Span[i] != old.Span[i] + new Vector3(i < 2 ? 11 : 10,20,30))
                throw new Exception("Subset or offset mismatch.");
        Console.WriteLine("Transform preview, selection, pivot, export and single-step undo passed.");
    }
}
