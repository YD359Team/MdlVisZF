using MdlVisZF.Core;
using System.Buffers.Binary;

internal static class RigEditingChecks
{
    internal static void Run(byte[] fixture, int bone)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        w.Write(fixture);
        w.Write("BONE"u8); w.Write(208);
        for (int i = 0; i < 2; i++)
        {
            w.Write(96); w.Write(new byte[80]); w.Write(bone+i); w.Write(-1); w.Write(256);
            w.Write(i); w.Write(i);
        }
        w.Write("GEOA"u8); w.Write(56);
        for (int i = 0; i < 2; i++) { w.Write(28); w.Write(new byte[20]); w.Write(i); }
        w.Write("ZZZZ"u8); w.Write(1); w.Write((byte)77);
        var original = buffer.ToArray();
        SkinFilterChecks.Run(original, bone);
        BindingChecks.Run(original, bone);
        var doc = new ModelDocument(buffer);
        var source = new ModelDocument(new MemoryStream(StarterModel.Cube()));
        var baseline = source.ExportGeometry();
        byte[] table = [..baseline, .."BPOS"u8,100,0,0,0, 2,0,0,0,..new byte[96],.."TAIL"u8,1,0,0,0,99];
        var bind = new ModelDocument(new MemoryStream(table));
        var m = bind.BindMatrix(1);
        m[11] = 4;
        bind.SetBindMatrix(1,1,m);
        var bytes = bind.ExportGeometry();
        var expected = table.ToArray();
        BinaryPrimitives.WriteSingleLittleEndian(expected.AsSpan(expected.Length-13),4);
        if (!expected.SequenceEqual(bytes) || new ModelDocument(new MemoryStream(bytes)).BindMatrix(1)[11] != 4)
            throw new Exception("BPOS patch changed unrelated data.");
        bind.Undo();
        if (bind.HasEdits || !table.SequenceEqual(bind.ExportGeometry())) throw new Exception("BPOS undo failed.");
        bind.Redo();
        if (!bytes.SequenceEqual(bind.ExportGeometry())) throw new Exception("BPOS redo failed.");
        table[baseline.Length+8] = 3;
        if (new ModelDocument(new MemoryStream(table)).BindPoseCount != -1) throw new Exception("Invalid BPOS accepted.");
        var mirror = source.BeginTransform(0,[0],0);
        if (!mirror.Preview(new(4,1,0),System.Numerics.Quaternion.Identity,System.Numerics.Vector3.One) ||
            !source.ApplyTransform(mirror)) throw new Exception("Mirror transform failed.");
        var mirrored = new ModelDocument(new MemoryStream(source.ExportGeometry())).Meshes[0].Positions.ToArray();
        if (mirrored[0].X != 20 || mirrored.Count(p => p.X == -20 && p.Y == mirrored[0].Y) != 3)
            throw new Exception("Mirror missed seam duplicates.");
        source.Undo();
        if (!baseline.SequenceEqual(source.ExportGeometry())) throw new Exception("Mirror undo failed.");
        if (source.BindNearest(0) != 12 || source.BindNearest(0) != 0)
            throw new Exception("Nearest pivot must affect only the lower half once.");
        var reopened = new ModelDocument(new MemoryStream(source.ExportGeometry())).Meshes[0];
        for (int i = 0; i < 24; i++)
            if (reopened.Weight(i,reopened.Positions.Span[i].Z < 0 ? 0 : 1) != 1)
                throw new Exception("Incorrect nearest pivot after export.");
        source.Undo();
        if (!source.ExportGeometry().SequenceEqual(baseline)) throw new Exception("Nearest pivot history.");
        if (source.BindNearest(0,[0,1]) != 1 || source.Meshes[0].Weight(3,1) != 1)
            throw new Exception("Nearest binding escaped selection.");
        source.Undo();
        var copy = source.CopyMesh(0);
        if (copy.BoneName != "Cube") throw new Exception("Rigid source bone not detected.");
        var named = original.ToArray();
        int node = named.AsSpan().IndexOf("BONE"u8)+12;
        "Cube"u8.CopyTo(named.AsSpan(node));
        var target = new ModelDocument(new MemoryStream(named));
        int pasted = target.PasteMesh(copy);
        if (new ModelDocument(new MemoryStream(target.ExportGeometry())).Meshes[pasted].Weight(0,bone) != 1)
            throw new Exception("Unique name failed to map to target bone.");
        "Cube"u8.CopyTo(named.AsSpan(node+104));
        var duplicate = new ModelDocument(new MemoryStream(named));
        int fallback = duplicate.PasteMesh(copy);
        if (duplicate.Meshes[fallback].RigidBone != null) throw new Exception("Ambiguous bone name accepted.");
        float unchanged = doc.Meshes[0].Weight(1,bone);
        doc.BindVertices(0,[0,2],bone,50);
        doc.CopyVertices(0,[2]);
        doc.BindVertices(0,[2],bone+1,100);
        int last = doc.PasteVertices(0)[0];
        doc.DeleteVertices(0,[3]);
        var weights = new ModelDocument(new MemoryStream(doc.ExportGeometry())).Meshes[0];
        if (Math.Abs(weights.Weight(0,bone)-.5f) > .003f || weights.Weight(1,bone) != unchanged ||
            weights.Weight(2,bone+1) != 1 || weights.Weight(last-1,bone) != weights.Weight(0,bone))
            throw new Exception("Selected weights lost across clipboard or topology changes.");
        if (weights.HasSkin)
        {
            var prior = doc.ExportGeometry();
            doc.PaintSkin(0,new Dictionary<int,float> { [0] = .5f, [1] = 0 },bone,100);
            var soft = new ModelDocument(new MemoryStream(doc.ExportGeometry())).Meshes[0];
            if (Math.Abs(soft.Weight(0,bone)-.75f) > .005f || soft.Weight(1,bone) != unchanged)
                throw new Exception("Soft SKIN strength failed.");
            doc.Undo();
            if (!prior.SequenceEqual(doc.ExportGeometry())) throw new Exception("Soft brush history.");
            doc.BindVertices(0,[0],bone,25);
            var result = new ModelDocument(new MemoryStream(doc.ExportGeometry())).Meshes[0];
            if (Math.Abs(result.Weight(0,bone)-.25f) > .003f ||
                Math.Abs(result.Weight(0,bone) + result.Weight(0,2) + result.Weight(0,bone > 255 ? 301 : 1)-1) > .0001f)
                throw new Exception("SKIN normalization mismatch.");
        }
        while (doc.CanUndo) doc.Undo();
        if (!original.SequenceEqual(doc.ExportGeometry())) throw new Exception("Vertex binding undo failed.");
        Console.WriteLine($"Selected vertex binding and weight roundtrip passed for node {bone}.");
        int n = doc.Meshes.Count;
        doc.BindMesh(1,bone);
        doc.DeleteVertices(1,[0]);
        doc.DeleteMesh(0);
        var data = doc.ExportGeometry();
        int Int(int p) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p));
        int b = data.AsSpan().IndexOf("BONE"u8)+8;
        int g = data.AsSpan().IndexOf("GEOA"u8);
        var check = new ModelDocument(new MemoryStream(data));
        if (Int(b+96) != -1 || Int(b+100) != -1 || Int(b+200) != 0 || Int(b+204) != 0 ||
            Int(g+4) != 28 || Int(g+32) != 0 || data[^1] != 77 || check.Meshes.Count != n-1 ||
            check.Meshes[0].Weight(0,bone) != 1 || check.Meshes[0].Positions.Length != 5)
            throw new Exception("Geoset reference or binding lost.");
        while (doc.CanUndo) doc.Undo();
        if (doc.HasEdits || !original.SequenceEqual(doc.ExportGeometry())) throw new Exception("Rig undo failed.");
        while (doc.CanRedo) doc.Redo();
        if (!data.SequenceEqual(doc.ExportGeometry())) throw new Exception("Rig redo failed.");
        int added = doc.AddPrimitive(Primitive.Plane);
        if (!doc.HasEdits) throw new Exception("Replacing geometry must mark dirty.");
        doc.BindMesh(added,bone);
        doc.DeleteMesh(0);
        if (new ModelDocument(new MemoryStream(doc.ExportGeometry())).Meshes[^1].Weight(0,bone) != 1)
            throw new Exception("Generated binding lost.");
        doc.DeleteMesh(doc.Meshes.Count-1);
        doc.Undo();
        doc.ExportGeometry();
        Console.WriteLine($"Geoset deletion, reference remap, binding and history passed for node {bone}.");
    }
}
