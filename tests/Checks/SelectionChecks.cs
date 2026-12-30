using MdlVisZF.Core;
using System.Numerics;

internal static class SelectionChecks
{
    internal static void Run()
    {
        SlideChecks.Run();
        // Four by three quads with alternating diagonals. No stored quad metadata.
        var points = Enumerable.Range(0,20).Select(i => new Vector3(i%5,i/5,0)).ToArray();
        List<ushort> indices = [];
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 4; x++)
            {
                int i = y*5 + x;
                int[] cell = x % 2 == 0 ? [0,1,6,0,6,5] : [0,1,5,1,6,5];
                foreach (int d in cell) indices.Add((ushort)(i+d));
            }
        var grid = new Geoset(points, indices.ToArray(), 0, 0);
        var vertices = MeshSelection.StepVertices(grid, new HashSet<int> { 0 }, true);
        if (!vertices.SetEquals([0,1,5,6]) || !MeshSelection.StepVertices(grid, vertices,false).SetEquals([0]))
            throw new Exception("Vertex step crossed two layers.");
        var edges = MeshSelection.StepEdges(grid, new HashSet<MeshEdge> { new(0,1) }, true);
        if (!edges.SetEquals([new(0,1),new(0,6),new(0,5),new(1,2),new(1,6)]) ||
            !MeshSelection.StepEdges(grid,edges,false).SetEquals([new(0,1)]))
            throw new Exception("Edge step missed shared endpoints.");
        var faces = MeshSelection.StepFaces(grid, new HashSet<int> { 0 }, true);
        if (!faces.SetEquals([0,1,2]) || !MeshSelection.StepFaces(grid,faces,false).SetEquals([0]))
            throw new Exception("Face step crossed a point contact.");
        if (!MeshSelection.Trace(grid,new(7,12),false).SetEquals([new(2,7),new(7,12),new(12,17)]) ||
            !MeshSelection.Trace(grid,new(12,7),true).SetEquals([new(5,10),new(6,11),new(7,12),new(8,13),new(9,14)]) ||
            MeshSelection.Trace(grid,new(0,1),false).Count != 14)
            throw new Exception("Loop, ring or boundary failed on alternating diagonals.");
        void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Unsafe selection accepted.");
        }
        Reject(() => MeshSelection.Trace(grid,new(0,6),true));
        Reject(() => MeshSelection.Trace(grid,new(0,19),false));
        var ambiguous = grid with { Indices = new ushort[] { 0,1,6,0,6,5,0,6,7 } };
        Reject(() => MeshSelection.Trace(ambiguous,new(0,6),false));

        var generated = new ModelDocument(new MemoryStream(StarterModel.Empty()));
        generated.AddPrimitive(Primitive.Cylinder);
        var shell = generated.Meshes[0];
        if (!MeshSelection.Trace(shell,new(2,3),true).SetEquals(
                Enumerable.Range(0,25).Select(i => new MeshEdge(2*i,2*i+1))))
            throw new Exception("Cylinder ring crossed an indexed cap seam.");

        var bytes = StarterModel.Cube();
        var doc = new ModelDocument(new MemoryStream(bytes));
        var cube = doc.Meshes[0];
        if (!MeshSelection.Trace(cube,new(0,1),false).SetEquals([new(0,1),new(1,2),new(2,3),new(0,3)]) ||
            !MeshSelection.Trace(cube,new(0,1),true).SetEquals([new(0,1),new(2,3)]))
            throw new Exception("Cube crossed a split normal.");
        Reject(() => doc.CutSeam(0,[new(0,1)]));
        Reject(() => doc.CutSeam(0,[new(0,2),new(0,18)]));
        if (doc.CanUndo) throw new Exception("Rejected seam polluted history.");
        var sides = doc.CutSeam(0,[new(0,2)]);
        var split = doc.ExportGeometry();
        var reopened = new ModelDocument(new MemoryStream(split)).Meshes[0];
        if (reopened.Positions.Length != 26 || sides.Count != 2 || MeshIslands.LinkedVertices(reopened,[1]).Length != 3 ||
            !reopened.Indices.Span[6..].SequenceEqual(cube.Indices.Span[6..]))
            throw new Exception("Open seam did not separate the top triangles.");
        doc.Undo();
        if (doc.CanUndo || !doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Seam undo failed.");
        doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(split)) throw new Exception("Seam redo failed.");
        Console.WriteLine("Verified selection steps, loop and ring traversal and undoable UV cuts.");
    }

    internal static void ClosedSeam(byte[] bytes, uint version)
    {
        var doc = new ModelDocument(new MemoryStream(bytes));
        var original = doc.Meshes[0];
        try
        {
            doc.CutSeam(0,[new(0,1)]);
            throw new Exception("Isolated edge on closed mesh should leave both tips connected.");
        }
        catch (InvalidOperationException) when (!doc.CanUndo) { }
        var sides = doc.CutSeam(0,[new(0,1),new(1,4),new(4,0)]);
        var exported = doc.ExportGeometry();
        var mesh = new ModelDocument(new MemoryStream(exported)).Meshes[0];
        if (sides.Count != 6 || mesh.Positions.Length != 9 || exported[^1] != 42 ||
            MeshIslands.LinkedVertices(mesh,[mesh.Indices.Span[0]]).Length != 3)
            throw new Exception("Closed seam did not isolate one triangle.");
        int bone = version >= 1400 ? 301 : version >= 1100 ? 1 : 0;
        int layer = exported.AsSpan().IndexOf("UVBS"u8) + 8 + 9*8;
        for (int i = 0; i < original.Indices.Length; i++)
        {
            int a = original.Indices.Span[i], b = mesh.Indices.Span[i];
            if (mesh.Positions.Span[b] != original.Positions.Span[a] || mesh.UV.Span[b] != original.UV.Span[a] ||
                mesh.Weight(b,bone) != original.Weight(a,bone) || BitConverter.ToSingle(exported,layer+8+8*b) != 10+a)
                throw new Exception("Seam altered a position, UV or binding.");
        }
        doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Closed seam undo failed.");
    }
}
