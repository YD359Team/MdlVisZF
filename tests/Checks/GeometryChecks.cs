using System.Numerics;
using System.Buffers.Binary;
using System.Text;
using MdlVisZF.Core;

internal static class GeometryChecks
{
    private static byte[] Fixture(uint version)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.UTF8, true);
        void Header(string tag, int count)
        {
            w.Write(Encoding.ASCII.GetBytes(tag));
            w.Write(count);
        }
        void Finish(long position, int subtract = 0)
        {
            long end = stream.Position;
            stream.Position = position;
            w.Write((int)(end - position) - subtract);
            stream.Position = end;
        }
        void Mesh(int lod, float shift)
        {
            long start = stream.Position;
            w.Write(0);
            float[] xyz = [1,0,0, 0,1,0, -1,0,0, 0,-1,0, 0,0,1.6f, 0,0,-1.6f];
            ushort[] faces = lod == 0
                ? [0,1,4, 1,2,4, 2,3,4, 3,0,4, 1,0,5, 2,1,5, 3,2,5, 0,3,5]
                : [0,1,4, 0,5,1, 0,4,5, 1,5,4];
            Header("VRTX", 6);
            for (int i = 0; i < xyz.Length; i++) w.Write(xyz[i] + (i % 3 == 0 ? shift : 0));
            Header("NRMS", 6);
            foreach (float n in xyz) w.Write(Math.Sign(n) * 1f);
            Header("PTYP", 1);
            w.Write(4);
            Header("PCNT", 1);
            w.Write(faces.Length);
            Header("PVTX", faces.Length);
            foreach (ushort value in faces) w.Write(value);
            Header("GNDX", 6);
            w.Write(new byte[6]);
            Header("MTGC", 1);
            w.Write(1);
            Header("MATS", 1);
            w.Write(0);
            w.Write(shift > 0 ? 1 : 0);
            w.Write(0);
            w.Write(0);
            if (version > 800)
            {
                w.Write(lod);
                w.Write(new byte[80]);
            }
            w.Write(new byte[32]);
            Header("UVAS", 1);
            Header("UVBS", 6);
            w.Write(new byte[48]);
            Finish(start);
        }

        w.Write("MDLX"u8);
        Header("VERS", 4);
        w.Write(version);
        Header("GEOS", 0);
        Mesh(0, -1.3f);
        Mesh(0, 1.3f);
        if (version > 800) Mesh(1, 0);
        Finish(20, 4);
        for (int i = 0; i < 2; i++)
        {
            Header("TEXS", 268);
            w.Write(i);
            byte[] path = new byte[260];
            if (i == 0) Encoding.UTF8.GetBytes(@"Textures\Crystal.blp").CopyTo(path, 0);
            w.Write(path);
            w.Write(3);
        }
        Header("MTLS", 0);
        long size = stream.Position - 4;
        for (int i = 0; i < 2; i++)
        {
            long start = stream.Position;
            w.Write(new byte[12]);
            if (version is 900 or 1000) w.Write(new byte[80]);
            Header("LAYS", 1);
            long layer = stream.Position;
            w.Write(new byte[12]);
            w.Write(version == 1100 ? -1 : i);
            w.Write(-1);
            w.Write(0);
            w.Write(1f);
            if (version >= 900) w.Write(1f);
            if (version >= 1000) w.Write(new byte[20]);
            if (version == 1100)
            {
                w.Write(0);
                w.Write(1);
                w.Write(i);
                w.Write(0);
            }
            Finish(layer);
            Finish(start);
        }
        Finish(size, 4);
        return stream.ToArray();
    }

    private static IReadOnlyList<Geoset> Parse(byte[] bytes)
    {
        using var file = new MemoryStream(bytes);
        return MdxGeometry.Read(file, MdxIndex.Read(file));
    }

    private static void CheckEdits(uint version)
    {
        byte[] bytes = [.. Fixture(version), .. "UNKN"u8, 3, 0, 0, 0, 7, 8, 9];
        using var input = new MemoryStream(bytes, writable: false);
        var model = new ModelDocument(input);
        var original = model.Meshes[0].Positions.Span;
        var delta = new Vector3(0.25f, 0, -0.75f);
        if (!model.Translate(0, delta) || !model.HasEdits || !model.CanUndo || model.CanRedo)
            throw new Exception("Move history missing.");
        var copy = model.ExportGeometry();
        var meshes = Parse(copy);
        for (int i = 0; i < original.Length; i++)
            if (meshes[0].Positions.Span[i] != original[i] + delta) throw new Exception("Move lost.");
        int start = bytes.AsSpan().IndexOf("VRTX"u8) + 8;
        for (int i = 0; i < bytes.Length; i++)
            if ((i < start || i >= start + original.Length * 12 || (i - start) % 12 is >= 4 and < 8) &&
                bytes[i] != copy[i]) throw new Exception($"Unrelated byte changed at {i}.");
        if (model.Undo() != 0 || model.HasEdits || !model.ExportGeometry().SequenceEqual(bytes))
            throw new Exception("Undo failed to restore original bytes.");
        if (model.Translate(0, Vector3.Zero) || model.Redo() != 0 || !copy.SequenceEqual(model.ExportGeometry()))
            throw new Exception("Redo failed.");
        model.Undo();
        model.Translate(1, Vector3.UnitZ);
        if (model.CanRedo || model.Offset(model.Meshes[0]) != Vector3.Zero)
            throw new Exception("History leaked between meshes.");
        try { model.Translate(1, new Vector3(float.NaN)); throw new Exception("Accepted NaN."); }
        catch (ArgumentOutOfRangeException) { }
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(temp.FullName, "copy.mdx");
            model.WriteNewFile(path);
            model.Undo();
            try { model.WriteNewFile(path); throw new Exception("Replaced an existing file."); }
            catch (IOException) { }
            if (temp.GetFiles().Length != 1 || File.ReadAllBytes(path).SequenceEqual(bytes))
                throw new Exception("Failed export corrupted the previous copy.");
        }
        finally { temp.Delete(true); }
    }

    public static void Run(string? output)
    {
        foreach (uint version in new uint[] { 800, 900, 1000, 1100 })
        {
            CheckEdits(version);
            using var sample = new MemoryStream(Fixture(version));
            var assets = ModelAssets.Read(sample, MdxIndex.Read(sample));
            if (assets.Warning != null || assets.Textures.Count != 2 || assets.MaterialCount != 2 ||
                assets.Textures[0].Path != @"Textures\Crystal.blp" || assets.Textures[1].Name != "Team color" ||
                assets.Uses.Count != 2 || assets.Uses[1] != new TextureUse(1, 0, 1, 0))
                throw new Exception($"Incorrect texture links for {version}.");
            var meshes = Parse(Fixture(version));
            if (meshes.Count != (version == 800 ? 2 : 3) || meshes[0].Indices.Length != 24 ||
                meshes[1].Positions.Length != 6 || meshes[1].Positions.Span[0].X != 2.3f ||
                meshes[1].MaterialId != 1 || meshes[^1].LevelOfDetail != (version == 800 ? -1 : 1))
                throw new Exception($"Incorrect mesh for {version}.");
        }

        byte[] data = Fixture(1100);
        void Reject(int position, uint value)
        {
            byte[] copy = (byte[])data.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(position), value);
            try { Parse(copy); }
            catch (InvalidDataException) { return; }
            throw new Exception($"Bad geometry accepted at {position}.");
        }
        Reject(24, 0);
        Reject(24, uint.MaxValue);
        Reject(24, 40);
        Reject(28, 0);
        Reject(32, uint.MaxValue);
        Reject(36, 0x7fc00000);
        Reject(data.AsSpan().IndexOf("PTYP"u8) + 8, 5);
        Reject(data.AsSpan().IndexOf("PCNT"u8) + 8, 21);
        Reject(data.AsSpan().IndexOf("PVTX"u8) + 8, 6);
        foreach (int offset in new[] { data.AsSpan().IndexOf("MTLS"u8) + 8, data.AsSpan().IndexOf("LAYS"u8) + 8 })
        {
            byte[] copy = (byte[])data.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(offset), uint.MaxValue);
            using var broken = new MemoryStream(copy);
            var assets = ModelAssets.Read(broken, MdxIndex.Read(broken));
            if (assets.Warning == null || assets.Uses.Count != 0 || assets.Textures.Count != 2 || Parse(copy).Count != 3)
                throw new Exception("Invalid material did not degrade safely.");
        }
        Console.WriteLine("Texture and material checks passed.");
        if (output != null) File.WriteAllBytes(output, data);
        Console.WriteLine("GEOS and editing checks passed.");
    }
}
