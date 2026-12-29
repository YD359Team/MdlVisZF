using MdlVisZF.Core;
using System.Numerics;

internal static class TopologyChecks
{
    internal static void Run(byte[] bytes)
    {
        var sample=StarterModel.Cube();
        var cut=new ModelDocument(new MemoryStream(sample));
        var rowsCut=cut.LoopCut(0,new(0,1));
        var resultCut=new ModelDocument(new MemoryStream(cut.ExportGeometry())).Meshes[0];
        if (rowsCut.Length!=12 || resultCut.Indices.Length!=84 || resultCut.Positions.Length!=36 ||
            rowsCut.Select(i=>resultCut.Positions.Span[i]).Distinct().Count()!=8 ||
            rowsCut.Any(i=>resultCut.Positions.Span[i].Z!=0) ||
            !rowsCut.Any(i=>resultCut.UV.Span[i]==new Vector2(.5f,.5f)))
            throw new Exception("Loop cut seam or interpolation failed.");
        cut.Undo();
        if (!cut.ExportGeometry().SequenceEqual(sample)) throw new Exception("Loop cut undo failed.");
        try { cut.LoopCut(0,new(0,2)); throw new Exception("Cut through a corner accepted."); }
        catch (InvalidOperationException) { }
        if (cut.CanUndo) throw new Exception("Invalid cut changed history.");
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
        var copies=doc.DuplicateVertices(0,first);
        var duplicate=doc.ExportGeometry();
        var both=first.Concat(copies).ToArray();
        var welded=doc.WeldVertices(0,both);
        if (welded.Length!=3 || !doc.ExportGeometry().SequenceEqual(bytes))
            throw new Exception("Weld did not restore the original triangle.");
        doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(duplicate)) throw new Exception("Weld undo failed.");
        doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Weld redo failed.");
        doc.Undo();
        doc.TransformUV(0,copies,Matrix3x2.CreateTranslation(1,0));
        if (doc.WeldVertices(0,both).Length!=6) throw new Exception("Weld erased a UV seam.");
        doc.Undo();
        doc.MoveVertices(0,copies,new(.003f,0,0));
        if (doc.WeldVertices(0,both,.001f).Length!=6 || doc.WeldVertices(0,both,.004f).Length!=3)
            throw new Exception("Weld distance mismatch.");
        doc.Undo();
        doc.Undo();
        Undo();
        var inset=doc.InsetFaces(0,[0],.25f);
        var insetMesh=Reopen();
        if (inset.Length!=1 || insetMesh.Positions.Length!=mesh.Positions.Length+3 ||
            insetMesh.Indices.Length!=mesh.Indices.Length+18) throw new Exception("Triangle inset failed.");
        Undo();
        if (mesh.Positions.Length==24)
        {
            var inside=doc.InsetFaces(0,[0,1],.25f);
            var panel=Reopen();
            if (panel.Positions.Length!=28 || panel.Indices.Length!=60 || inside.Length!=2 ||
                panel.UV.Span[24]!=new Vector2(.125f,.875f) ||
                panel.Positions.Span[24]!=new Vector3(16,12,-12))
                throw new Exception("Inset perimeter or UV mismatch.");
            doc.ExtrudeFaces(0,inside,default);
            if (Reopen().Indices.Length!=84) throw new Exception("Inset cap selection failed.");
            doc.Undo();
            Undo();
        }
        else
        {
            try { doc.InsetFaces(0,[0,1]); throw new Exception("Bent inset accepted."); }
            catch (InvalidOperationException) { }
        }
        var tops=doc.ExtrudeIndividual(0,[0,1],.25f);
        var separate=Reopen();
        if (tops.Length!=6 || separate.Indices.Length!=mesh.Indices.Length+36 ||
            Math.Abs(Vector3.Distance(separate.Positions.Span[tops[0]],mesh.Positions.Span[first[0]])-.25f)>.0001f)
            throw new Exception("Individual extrusion failed.");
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
