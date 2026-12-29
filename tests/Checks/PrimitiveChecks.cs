using System.Numerics;
using MdlVisZF.Core;

internal static class PrimitiveChecks
{
    public static void Run(byte[] modern)
    {
        byte[] empty = StarterModel.Empty();
        var model = new ModelDocument(new MemoryStream(empty));
        if (model.Meshes.Count != 0 || model.HasEdits) throw new Exception("New document has geometry.");
        foreach (var type in Enum.GetValues<Primitive>())
        {
            int id = model.AddPrimitive(type);
            var current = model.Meshes[id];
            var t = current.Indices.Span;
            var p = current.Positions.Span;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = p[t[i]], b = p[t[i+1]], c = p[t[i+2]];
                var normal = Vector3.Cross(b-a,c-a);
                if (Vector3.Dot(normal,type == Primitive.Plane ? Vector3.UnitZ : a) <= 0)
                    throw new Exception($"Degenerate or inverted {type}.");
            }
            model.Translate(id, Vector3.UnitX * id);
            var check = new ModelDocument(new MemoryStream(model.ExportGeometry()));
            if (check.Meshes.Count != id+1 || !check.Meshes[id].UV.Span.SequenceEqual(current.UV.Span))
                throw new Exception("Lost primitive UVs.");
        }
        var saved = model.ExportGeometry();
        model.DeleteVertices(1,[1,2,3]);
        model.ExportGeometry();
        model.Undo();
        while (model.CanUndo) model.Undo();
        if (model.HasEdits || !empty.SequenceEqual(model.ExportGeometry())) throw new Exception("Primitive undo failed.");
        while (model.Meshes.Count != 4 || model.Offset(model.Meshes[3]) == default)
            if (model.Redo() == null) throw new Exception("Primitive redo failed.");
        if (!saved.SequenceEqual(model.ExportGeometry())) throw new Exception("Creation history mismatch.");
        var imported = new ModelDocument(new MemoryStream(modern));
        if (Math.Abs(imported.Position(0).X + 1.3f) > 1e-5f || Math.Abs(imported.Position(1).X - 1.3f) > 1e-5f)
            throw new Exception("Demo crystal centers must differ.");
        int near = imported.AddBeside(Primitive.Cube, 0, 0);
        var cube = imported.Meshes[near].Positions.ToArray();
        if (cube.Min(v => v.X) <= 2.3f || cube.Max(v => v.X) > 4.1f || imported.Position(near).X < 3)
            throw new Exception("New cube should fit beside the crystals.");
        imported.Translate(near, Vector3.UnitZ);
        if (imported.Position(near).Z != 1 || imported.Position(near, [0]) != cube[0] + Vector3.UnitZ)
            throw new Exception("Position must include translation.");
        imported.Undo();
        imported.Undo();
        if (!modern.SequenceEqual(imported.ExportGeometry())) throw new Exception("Placement undo failed.");
        Console.WriteLine("Crystal centers, adaptive placement and vertex positions passed.");
        int added = imported.AddPrimitive(Primitive.Cylinder);
        if (new ModelDocument(new MemoryStream(imported.ExportGeometry())).Meshes.Count != added+1)
            throw new Exception("Add to imported Reforged model failed.");
        imported.Undo();
        if (!modern.SequenceEqual(imported.ExportGeometry())) throw new Exception("Original model changed.");
        imported.Translate(0, Vector3.UnitX);
        imported.TransformUV(0, [0], Matrix3x2.CreateTranslation(.1f, 0));
        var copy = imported.CopyMesh(0);
        var face = imported.CopyMesh(0, imported.Meshes[0].Indices.Span[..3].ToArray().Select(i => (int)i), new HashSet<int> { 0 });
        imported.Undo();
        imported.Undo();
        var target = new ModelDocument(new MemoryStream(empty));
        target.PasteMesh(copy);
        target.PasteMesh(face);
        var pasted = new ModelDocument(new MemoryStream(target.ExportGeometry()));
        if (pasted.Meshes[0].Positions.Span[0] != imported.Meshes[0].Positions.Span[0] + Vector3.UnitX ||
            pasted.Meshes[0].UV.Span[0].X != .1f || pasted.Meshes[1].Indices.Length != 3 ||
            pasted.Meshes[1].Positions.Length != 3 || imported.HasEdits)
            throw new Exception("Cross-scene copy changed or lost data.");
        target.Undo(); target.Undo();
        if (!empty.SequenceEqual(target.ExportGeometry())) throw new Exception("Paste undo failed.");
        target.Redo();
        imported.PasteMesh(target.CopyMesh(0), 1);
        if (new ModelDocument(new MemoryStream(imported.ExportGeometry())).Meshes[^1].MaterialId != 1)
            throw new Exception("Target material mismatch.");
        Console.WriteLine("Scene clipboard, MDX 1800 to Classic and back, selection and independent history passed.");
        Console.WriteLine("Empty document, primitive winding, export, undo, redo and Reforged insertion passed.");
    }
}
