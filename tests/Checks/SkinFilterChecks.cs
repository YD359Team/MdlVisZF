using MdlVisZF.Core;

internal static class SkinFilterChecks
{
    internal static void Run(byte[] fixture, int bone)
    {
        ModelDocument Read(byte[] data) => new(new MemoryStream(data));
        var doc = Read(fixture);
        void Reject(Action operation)
        {
            var before = doc.ExportGeometry();
            try { operation(); }
            catch (InvalidOperationException) when (doc.ExportGeometry().SequenceEqual(before)) { return; }
            throw new Exception("Skin filter failed to reject input atomically.");
        }
        var stroke = new Dictionary<int,float> { [0] = 1, [1] = 1, [4] = 0 };
        if (!doc.Meshes[0].HasSkin)
        {
            Reject(() => doc.SmoothSkin(0, stroke));
            Reject(() => doc.NormalizeSkin(0));
            return;
        }
        // The unedited synthetic skin refers to missing bones. Do not spread their weights.
        Reject(() => doc.SmoothSkin(0, stroke));
        doc.BindMesh(0, bone);
        doc.BindVertices(0,[1],bone+1);
        var prior = doc.ExportGeometry();
        Reject(() => doc.NormalizeSkin(0,[]));
        Reject(() => doc.SmoothSkin(0,new Dictionary<int,float> { [2] = float.NaN }));
        if (doc.NormalizeSkin(0) != 0 || doc.SmoothSkin(0, stroke) != 2)
            throw new Exception("Expected two changed vertices.");
        var edited = doc.ExportGeometry();
        var mesh = Read(edited).Meshes[0];
        // Octahedron vertices have four distinct neighbors. Row 1 must not sample the new row 0.
        if (mesh.Weight(0,bone+1) != .2f || mesh.Weight(1,bone+1) != .2f ||
            mesh.Weight(4,bone+1) != 0 || mesh.Weight(5,bone+1) != 0)
            throw new Exception("Smoothing crossed the mask or used already modified neighbors.");
        doc.Undo();
        if (!prior.SequenceEqual(doc.ExportGeometry())) throw new Exception("Stroke undo failed.");
        doc.Redo();
        if (!edited.SequenceEqual(doc.ExportGeometry())) throw new Exception("Stroke redo failed.");
        doc.Undo();
        doc.SmoothSkin(0,new Dictionary<int,float> { [0] = .5f });
        if (Math.Abs(doc.Meshes[0].Weight(0,bone+1) - .1f) > .003f) throw new Exception("Soft smoothing failed.");

        int offset = prior.AsSpan().IndexOf("SKIN"u8) + 8;
        int stride = bone > 255 ? 2 : 1;
        var bad = prior.ToArray();
        bad[offset+4*stride] = 50;
        bad[offset+12*stride] = 60;
        doc = Read(bad);
        if (doc.NormalizeSkin(0,[0]) != 1 || doc.NormalizeSkin(0,[0]) != 0)
            throw new Exception("Normalization should be idempotent.");
        var fixedBytes = doc.ExportGeometry();
        if (fixedBytes[offset+4*stride] != 255 || fixedBytes[offset+12*stride] != 60)
            throw new Exception("Normalization ignored selection.");
        doc.Undo();
        if (!bad.SequenceEqual(doc.ExportGeometry())) throw new Exception("Normalization undo failed.");

        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(fixture);
        writer.Write("BONE"u8);
        writer.Write(4*104);
        for (int i = 2; i < 6; i++)
        {
            writer.Write(96); writer.Write(new byte[80]); writer.Write(bone+i);
            writer.Write(-1); writer.Write(256); writer.Write(-1); writer.Write(-1);
        }
        doc = Read(buffer.ToArray());
        for (int i = 0; i < 6; i++) doc.BindVertices(0,[i],bone+i);
        doc.SmoothSkin(0,new Dictionary<int,float> { [0] = 1 });
        var limited = Read(doc.ExportGeometry()).Meshes[0];
        if (limited.Weight(0,bone+5) != 0 || new[]{0,1,3,4}.Sum(i => limited.Weight(0,bone+i)) < .9999f)
            throw new Exception("Influence reduction failed.");
        Console.WriteLine($"Verified SKIN smoothing, four-influence limit and normalization for bone {bone}.");
    }
}
