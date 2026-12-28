using MdlVisZF.Core;
using System.Numerics;

internal static class TopologyChecks
{
    internal static void Run(byte[] bytes)
    {
        var doc = new ModelDocument(new MemoryStream(bytes));
        var mesh = doc.Meshes[0];
        var first = mesh.Indices.Span[..3].ToArray().Select(i => (int)i).ToArray();
        Geoset Reopen() => new ModelDocument(new MemoryStream(doc.ExportGeometry())).Meshes[0];
        void Undo()
        {
            if (doc.Undo() != 0 || !doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Topology undo failed.");
        }
        doc.DeleteFaces(0,[0]);
        if (Reopen().Indices.Length != mesh.Indices.Length-3) throw new Exception("Face removal failed.");
        doc.CreateFace(0,first);
        if (Reopen().Indices.Length != mesh.Indices.Length) throw new Exception("Triangle fill failed.");
        doc.Undo();
        Undo();
        doc.DeleteFaces(0,[0], cut: true);
        if (doc.PasteVertices(0).Length != 3 || Reopen().Indices.Length != mesh.Indices.Length)
            throw new Exception("Face clipboard included unrelated triangles.");
        doc.Undo();
        Undo();
        doc.CopyVertices(0,first);
        doc.DuplicateVertices(0,Enumerable.Range(0,mesh.Positions.Length),[1]);
        if (Reopen().Indices.Length != mesh.Indices.Length+3) throw new Exception("Face mask ignored.");
        Undo();
        if (doc.PasteVertices(0).Length != 3) throw new Exception("Duplicate overwrote clipboard.");
        Undo();
        doc.MergeVertices(0, first.Take(2));
        if (Reopen().Positions.Length != mesh.Positions.Length - 1) throw new Exception("Merge failed.");
        Undo();
        var cap = doc.ExtrudeFaces(0,[0,1], default);
        var result = Reopen();
        if (cap.Length != 4 || result.Indices.Length != mesh.Indices.Length+24 ||
            result.UV.Span[cap[0]] != mesh.UV.Span[first[0]] ||
            result.Positions.Span[cap[0]] == mesh.Positions.Span[first[0]])
            throw new Exception("Extrusion or boundary edge count failed.");
        var pose = new Dictionary<int,Matrix4x4> { [1] = Matrix4x4.CreateTranslation(1,2,3), [301] = Matrix4x4.CreateTranslation(4,5,6) };
        if (mesh.Deform(first[0],default,pose) != result.Deform(cap[0],default,pose))
            throw new Exception("Extrusion lost skin.");
        Undo();
        try { doc.ExtrudeFaces(0,[0],new(float.NaN,0,0)); throw new Exception("Accepted invalid extrusion."); }
        catch (InvalidOperationException) { }
        if (doc.CanUndo) throw new Exception("Invalid command modified history.");
        Console.WriteLine("Face removal, creation, duplicate, merge and region extrusion passed.");
    }
}
