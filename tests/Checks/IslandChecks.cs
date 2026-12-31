using MdlVisZF.Core;
using System.Numerics;

internal static class IslandChecks
{
    internal static void Cube()
    {
        Inspect();
        var bytes = StarterModel.Cube();
        var doc = new ModelDocument(new MemoryStream(bytes));
        var mesh = doc.Meshes[0];
        if (!MeshIslands.LinkedVertices(mesh, [2]).SequenceEqual([0,1,2,3]) ||
            MeshIslands.LinkedVertices(mesh, []).Length != 0)
            throw new Exception("Linked selection crossed an indexed seam.");
        var point = new Vector2(.31f, .52f);
        var hit = MeshIslands.PickUV(mesh, point);
        if (!hit.SequenceEqual([0,1]) || !MeshIslands.PickUV(mesh, point, hit.ToHashSet()).SequenceEqual([2,3]) ||
            MeshIslands.PickUV(mesh, new(-1,-1)).Length != 0)
            throw new Exception("Incorrect stacked UV island picking.");
        void Reject(Action operation)
        {
            try { operation(); }
            catch (InvalidOperationException) when (!doc.CanUndo && doc.ExportGeometry().SequenceEqual(bytes)) { return; }
            throw new Exception("Invalid island edit was not rejected atomically.");
        }
        Reject(() => doc.SplitFaces(0, []));
        Reject(() => doc.SplitFaces(0, [-1]));
        Reject(() => doc.UnwrapFaces(0, Enumerable.Range(0,12), UVProjection.Planar));
        Reject(() => doc.PackIslands(0, .45));
        if (doc.SplitFaces(0, [0,1]) != 0 || doc.CanUndo) throw new Exception("No-op split changed history.");

        if (doc.PackIslands(0) != 6) throw new Exception("Expected six cube islands.");
        var packed = new ModelDocument(new MemoryStream(doc.ExportGeometry())).Meshes[0];
        CheckPackedCube(packed);
        if (UVInspection.OverlappingFaces(mesh).Length != 12 || UVInspection.OverlappingFaces(packed).Length != 0)
            throw new Exception("UV inspection failed to distinguish stacked and packed islands.");
        doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Pack did not undo.");
        if (doc.UnwrapFaces(0, Enumerable.Range(0,12), UVProjection.Box) != 6)
            throw new Exception("Box projection lost cube seams.");
        CheckPackedCube(doc.Meshes[0]);
        doc.Undo();
        doc.BindVertices(0, [0,2], 1);
        if (doc.SplitFaces(0, [0]) != 2) throw new Exception("Only two diagonal vertices should split.");
        var edited = doc.ExportGeometry();
        var cut = new ModelDocument(new MemoryStream(edited)).Meshes[0];
        if (cut.Positions.Length != 26 || cut.Indices.Length != 36 || cut.Weight(24,1) != 1 ||
            cut.Weight(25,1) != 1 || MeshIslands.LinkedVertices(cut, [1]).Length != 3 ||
            !cut.Indices.Span[3..].SequenceEqual(mesh.Indices.Span[3..]))
            throw new Exception("Split changed neighboring faces or edited weights.");
        doc.Undo();
        doc.Redo();
        if (!edited.SequenceEqual(doc.ExportGeometry())) throw new Exception("Split redo mismatch.");

        var generated = new ModelDocument(new MemoryStream(StarterModel.Empty()));
        generated.AddPrimitive(Primitive.Plane);
        generated.UnwrapFaces(0, [0], UVProjection.Planar);
        if (new ModelDocument(new MemoryStream(generated.ExportGeometry())).Meshes[0].Positions.Length != 6)
            throw new Exception("Generated plane projection failed.");
    }

    private static void Inspect()
    {
        static Geoset Triangles(params Vector2[] uv) => new(new Vector3[uv.Length],
            Enumerable.Range(0, uv.Length).Select(i => (ushort)i).ToArray(), 0, 0) { UV = uv };
        var unit = Triangles(new(0,0),new(1,0),new(0,1)) with
        {
            Positions = new Vector3[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY }
        };
        var wide = unit with { UV = new Vector2[]{ new(2,2),new(1.5f,2),new(2,3) } };
        var shear = unit with { UV = new Vector2[]{ new(0,0),new(1,0),new(1,1) } };
        var collapsed = unit with { UV = new Vector2[3] };
        if (UVInspection.StretchRatios(unit)[0] != 1 || UVInspection.StretchRatios(wide)[0] != 2 ||
            UVInspection.StretchRatios(wide,1024,512)[0] != 1 ||
            Math.Abs(UVInspection.StretchRatios(shear)[0]-2.618034f)>.0001f ||
            !float.IsPositiveInfinity(UVInspection.StretchRatios(collapsed)[0]))
            throw new Exception("UV stretch failed for a mirror, unequal texture dimensions, shear or collapse.");
        var stacked = Triangles(new(0,0),new(1,0),new(0,1),new(0,0),new(1,0),new(.01f,.01f));
        if (UVInspection.PickCorner(stacked,Vector2.Zero,.1f) != 0 ||
            UVInspection.PickCorner(stacked,Vector2.Zero,.1f,0) != 3 ||
            UVInspection.PickCorner(stacked,Vector2.Zero,.1f,3) != 0 ||
            UVInspection.PickCorner(stacked,new(.01f,.01f),.1f,0) != 5 ||
            UVInspection.PickCorner(stacked,Vector2.One,.1f) != -1)
            throw new Exception("UV corner picking crossed distinct rows.");
        Console.WriteLine("Verified UV stretch ratios, rectangular textures, shear and stacked UV corner picking.");
        var contacts = Triangles(
            new(0,0), new(1,0), new(0,1),
            new(1,0), new(0,1), new(1,1),
            new(0,1), new(-1,1), new(0,2),
            new(0,0), new(.5f,.5f), new(1,1));
        if (UVInspection.OverlappingFaces(contacts).Length != 0 ||
            !UVInspection.CollapsedFaces(contacts).SequenceEqual([3]))
            throw new Exception("Boundary or degenerate contact reported as an overlap.");
        var overlaps = Triangles(
            new(-5,-1), new(-1,-1), new(-5,3),
            new(-4,0), new(-4,.2f), new(-3,0),
            new(-4,.4f), new(-4,.6f), new(-3,.4f),
            new(1,0), new(3,0), new(2,2),
            new(1,1), new(3,1), new(2,-1),
            new(20,0), new(21,0), new(21,1));
        if (!UVInspection.OverlappingFaces(overlaps).SequenceEqual([0,1,2,3,4]))
            throw new Exception("Missed nested, reversed or crossing UV faces.");
    }

    private static void CheckPackedCube(Geoset mesh)
    {
        var uv = mesh.UV.Span;
        for (int i = 0; i < 24; i += 4)
        {
            var a = Vector2.Min(uv[i],uv[i+2]);
            var b = Vector2.Max(uv[i],uv[i+2]);
            if (a.X < .00999f || a.Y < .00999f || b.X > .99001f || b.Y > .99001f ||
                Math.Abs(b.X-a.X-(b.Y-a.Y)) > .00001f || b.X-a.X < .3f)
                throw new Exception("UV atlas distorted a square or escaped the tile.");
            for (int j = 0; j < i; j += 4)
            {
                var min = Vector2.Min(uv[j],uv[j+2]);
                var max = Vector2.Max(uv[j],uv[j+2]);
                if (Math.Max(Math.Max(min.X-b.X, a.X-max.X), Math.Max(min.Y-b.Y, a.Y-max.Y)) < .00999f)
                    throw new Exception("Packed UV islands overlap.");
            }
        }
    }

    internal static void WithExtraUV(byte[] bytes, uint version)
    {
        var doc = new ModelDocument(new MemoryStream(bytes));
        var mesh = doc.Meshes[0];
        if (doc.UnwrapFaces(0, [0], UVProjection.Planar) != 1) throw new Exception("Expected a single chart.");
        byte[] export = doc.ExportGeometry();
        var result = new ModelDocument(new MemoryStream(export)).Meshes[0];
        if (result.Positions.Length != 9 || !result.Indices.Span[3..].SequenceEqual(mesh.Indices.Span[3..]) ||
            !result.UV.Span[..6].SequenceEqual(mesh.UV.Span) || export[^1] != 42)
            throw new Exception("Unwrap disturbed another face or an opaque chunk.");
        int second = export.AsSpan().IndexOf("UVBS"u8) + 8 + 9*8;
        int bone = version >= 1400 ? 301 : version >= 1100 ? 1 : 0;
        for (int j = 0; j < 3; j++)
        {
            int src = mesh.Indices.Span[j], dst = result.Indices.Span[j];
            if (dst < 6 || result.Positions.Span[dst] != mesh.Positions.Span[src] ||
                result.Weight(dst,bone) != mesh.Weight(src,bone) ||
                BitConverter.ToSingle(export, second+8+dst*8) != 10+src ||
                BitConverter.ToSingle(export, second+12+dst*8) != -1)
                throw new Exception("Unwrap lost binding or UV1.");
        }
        doc.Undo();
        if (doc.CanUndo || !doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Unwrap was not atomic.");
        doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(export)) throw new Exception("Unwrap redo mismatch.");
        Console.WriteLine($"Verified indexed split and UV projection with extra channels on MDX {version}.");
    }
}
