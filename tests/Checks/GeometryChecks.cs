using System.Numerics;
using System.Buffers.Binary;
using System.Text;
using MdlVisZF.Core;

internal static class GeometryChecks
{
    private static byte[] Crystal(bool amber)
    {
        byte[] data = new byte[1180 + 4096];
        "BLP1"u8.CopyTo(data);
        void Set(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), value);
        Set(4, 1);
        Set(12, 64);
        Set(16, 64);
        Set(20, 5);
        Set(28, 1180);
        Set(92, 4096);
        for (int i = 0; i < 128; i++)
        {
            data[156 + i * 4] = (byte)(amber ? 18 + i : 128 + i);
            data[157 + i * 4] = (byte)(amber ? 85 + i : 140 + i * 9 / 10);
            data[158 + i * 4] = (byte)(amber ? 192 + i / 2 : 14 + i * 3 / 4);
        }
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                int d = Math.Abs(32 - x) + Math.Abs(32 - y);
                int shade = (x < 32 ? 42 : 0) + (63 - y) + d % 12;
                if (d % 16 < 2 || y == 32) shade = 125;
                data[1180 + y * 64 + x] = (byte)shade;
            }
        return data;
    }

    private static void TextureChecks()
    {
        var bytes = Crystal(false);
        var image = PreviewTexture.Read(new MemoryStream(bytes));
        var raw=image.ToTga();
        raw[21]=73;
        var alpha=PreviewTexture.Read(new MemoryStream(raw));
        PaintHistoryChecks.Run(alpha);
        var blp=alpha.ToBlp();
        if (BitConverter.ToInt32(blp,32)!=1180+8192) throw new Exception("Missing second mip.");
        foreach (var encoded in new[]{alpha.ToPng(),alpha.ToTga(),blp})
            if (!PreviewTexture.Read(new MemoryStream(encoded)).Pixels.Span.SequenceEqual(alpha.Pixels.Span))
                throw new Exception("Texture RGBA round trip failed.");
        byte[] rle=[0,0,10,0,0,0,0,0,0,0,0,0,2,0,1,0,24,0,129,3,2,1];
        if (!PreviewTexture.Read(new MemoryStream(rle)).Pixels.Span.SequenceEqual(new byte[]{1,2,3,255,1,2,3,255}))
            throw new Exception("RLE packet mismatch.");
        var painted = image.Paint([new(0,0),new(1,0)],1,0x765432,out var strip);
        if (strip!=new PreviewTexture.PaintArea(0,0,64,2)) throw new Exception("Invalid stroke strip.");
        var stamped=alpha.Paint([new(0,0)],2,0xffffff,out var corner);
        if (corner!=new PreviewTexture.PaintArea(0,0,3,3) || stamped.Pixels.Span[3]!=73 ||
            stamped.Pixels.Span[0]!=255) throw new Exception("Brush lost alpha or exceeded texture bounds.");
        image.Paint([new(1,1)],1,0,out var endStamp);
        if (endStamp!=new PreviewTexture.PaintArea(62,62,2,2)) throw new Exception("Bad bottom-right stamp.");
        image.Paint([new(.5f,.5f)],3,0,out var middleStamp);
        if (middleStamp!=new PreviewTexture.PaintArea(29,29,7,7)) throw new Exception("Bad middle stamp.");
        if (painted.Pixels.Span[32*4]!=0x76 || painted.Pixels.Span[3]!=255 || painted.ToPng()[1]!=80)
            throw new Exception("Texture stroke failed.");
        if (image.Width != 64 || image.Pixels.Span[2] != 253 || image.Pixels.Span[3] != 255)
            throw new Exception("BLP palette mismatch.");
        void Invalid(byte[] input)
        {
            try { PreviewTexture.Read(new MemoryStream(input)); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid texture accepted.");
        }
        Invalid(bytes[..^1]);
        bytes[31] = 127;
        Invalid(bytes);
        byte[] modern = new byte[164];
        "DDS "u8.CopyTo(modern);
        modern[4] = 124; modern[76] = 32; modern[12] = modern[16] = 4;
        "DX10"u8.CopyTo(modern.AsSpan(84));
        modern[128] = 98;
        modern[148] = 64; // BC7 mode 6 with identical black endpoints
        if (PreviewTexture.Read(new MemoryStream(modern)).Pixels.Length != 64) throw new Exception("BC7 failed.");
        Invalid(modern[..^1]);
        modern[128] = 71;
        modern[28] = 2;
        modern[157] = 248;
        var small = PreviewTexture.Read(new MemoryStream(modern), 16);
        if (small.Width != 2 || small.Pixels.Span[0] != 255) throw new Exception("DX10 mip fallback failed.");
        if (PreviewTexture.Read(new MemoryStream(modern), 64, 16).Width != 2)
            throw new Exception("DDS did not share the mip budget.");
        modern[28] = 1;
        modern[12] = modern[16] = 1;
        modern[128] = 87;
        modern[148] = 9; modern[149] = 20; modern[150] = 122; modern[151] = 77;
        if (!PreviewTexture.Read(new MemoryStream(modern)).Pixels.Span.SequenceEqual(new byte[] {122,20,9,77}))
            throw new Exception("DX10 BGRA channel order.");
        var rgb = new byte[136];
        "DDS "u8.CopyTo(rgb);
        rgb[4] = 124; rgb[76] = 32; rgb[8] = 8; rgb[20] = 4;
        rgb[12] = 2; rgb[16] = 1; rgb[80] = 64; rgb[88] = 24;
        rgb[94] = rgb[97] = rgb[100] = 255;
        rgb[132] = 123;
        if (PreviewTexture.Read(new MemoryStream(rgb)).Pixels.Span[6] != 123)
            throw new Exception("Padded RGB row stride.");
        Invalid(rgb[..^1]);
        rgb[20] = 1;
        Invalid(rgb);
        foreach (int format in new[] { 1, 3, 5 })
        {
            var dds = new byte[format == 1 ? 136 : 144];
            "DDS "u8.CopyTo(dds);
            dds[4] = 124;
            dds[76] = 32;
            dds[12] = 3;
            dds[16] = 4;
            Encoding.ASCII.GetBytes($"DXT{format}").CopyTo(dds, 84);
            if (format != 1) dds[128] = 255;
            dds[^7] = 248;
            var pixels = PreviewTexture.Read(new MemoryStream(dds)).Pixels.Span;
            if (pixels.Length != 48 || pixels[0] != 255 || pixels[1] != 0 || pixels[3] != 255)
                throw new Exception("DDS color mismatch.");
            Invalid(dds[..^1]);
        }
    }

    private static byte[] Fixture(uint version, bool teamBase = false, bool skin = false, bool secondUV = false, bool hdMaps = false)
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
            if (skin)
            {
                Header("SKIN", 48);
                for (int i = 0; i < 6; i++)
                    foreach (int value in new[] { version >= 1400 ? 301 : 1, 2, 0, 0, 85, 170, 0, 0 })
                        if (version >= 1400) w.Write((ushort)value); else w.Write((byte)value);
            }
            Header("UVAS", secondUV ? 2 : 1);
            Header("UVBS", 6);
            foreach (float value in new float[] { 0, .5f, .5f, .5f, 1, .5f, .5f, .5f, .5f, 0, .5f, 1 })
                w.Write(value);
            if (secondUV)
            {
                Header("UVBS", 6);
                for (int i = 0; i < 6; i++) { w.Write(10f+i); w.Write(-1f); }
            }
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
            bool layered = teamBase && i == 0;
            Header("LAYS", layered ? 2 : 1);
            if (layered)
            {
                w.Write(28);
                w.Write(new byte[8]);
                w.Write(1);
                w.Write(-1);
                w.Write(0);
                w.Write(1f);
            }
            long layer = stream.Position;
            w.Write(new byte[12]);
            w.Write(version >= 1100 ? -1 : i);
            w.Write(-1);
            w.Write(0);
            w.Write(1f);
            if (version >= 900) w.Write(1f);
            if (version >= 1000) w.Write(new byte[20]);
            if (version >= 1100)
            {
                w.Write(hdMaps ? 1 : 0);
                w.Write(hdMaps ? 4 : 1);
                w.Write(i);
                w.Write(0);
                if (hdMaps)
                    for (int slot = 1; slot <= 3; slot++) { w.Write(1-i); w.Write(slot); }
            }
            Finish(layer);
            Finish(start);
        }
        Finish(size, 4);
        foreach (bool amber in new[] { false, true })
        {
            byte[] image = Crystal(amber);
            Header("ZFTX", image.Length);
            w.Write(image);
        }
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
        var skinned = Parse(Fixture(1100, skin: true))[0];
        var pose = new Dictionary<int, Matrix4x4>
        {
            [1] = Matrix4x4.CreateTranslation(3, 0, 0),
            [2] = Matrix4x4.CreateTranslation(0, 3, 0)
        };
        if (skinned.Deform(0, Vector3.Zero, pose) != new Vector3(1, 2, 0))
            throw new Exception("HD skin did not override Classic groups.");
        pose[301] = pose[1];
        pose.Remove(1);
        var wide = Parse(Fixture(1800, skin: true))[0];
        PlaybackChecks.Run(Parse(Fixture(800))[0], skinned, wide);
        if (wide.Deform(0, Vector3.Zero, pose) != new Vector3(1, 2, 0) || wide.UV.Length != 6)
            throw new Exception("Wide bone IDs or UV offset lost.");
        foreach (uint revision in new uint[] { 800, 1100, 1800 })
        {
            byte[] vertexData = [.. Fixture(revision, skin: revision > 800, secondUV: true), .. "ZZZZ"u8, 1,0,0,0,42];
            IslandChecks.WithExtraUV(vertexData, revision);
            SelectionChecks.ClosedSeam(vertexData, revision);
            var doc = new ModelDocument(new MemoryStream(vertexData));
            var source = doc.Meshes[0];
            doc.AssignMaterial(0, 1);
            if (doc.ExportGeometry().Zip(vertexData).Count(p => p.First != p.Second) != 1)
                throw new Exception("Assignment changed unrelated bytes.");
            doc.TransformUV(0, [4], Matrix3x2.CreateTranslation(.25f, -.5f));
            var moved = Parse(doc.ExportGeometry())[0];
            if (moved.UV.Span[4] != new Vector2(.75f, -.5f) || moved.UV.Span[0] != source.UV.Span[0])
                throw new Exception("UV selection mismatch.");
            doc.CopyVertices(0, [4]);
            doc.DeleteVertices(0, [4]);
            int duplicate = doc.PasteVertices(0)[0];
            doc.TransformUV(0, [duplicate], Matrix3x2.CreateScale(2));
            byte[] updated = doc.ExportGeometry();
            int layer = updated.AsSpan().IndexOf("UVBS"u8) + 8 + 6*8;
            if (!updated.AsSpan(layer, 4).SequenceEqual("UVBS"u8) ||
                BinaryPrimitives.ReadSingleLittleEndian(updated.AsSpan(layer + 8 + 4*8)) != 15 ||
                BinaryPrimitives.ReadSingleLittleEndian(updated.AsSpan(layer + 8 + 5*8)) != 14)
                throw new Exception("UV1 lost during UV0 editing and topology remap.");
            var edited = Parse(updated)[0];
            if (edited.MaterialId != 1 || edited.UV.Span[duplicate] != new Vector2(1.5f,-1))
                throw new Exception("UV or material lost after topology changes.");
            while (doc.CanUndo) doc.Undo();
            if (!doc.ExportGeometry().SequenceEqual(vertexData)) throw new Exception("Surface undo mismatch.");
            doc.Redo();
            if (doc.Meshes[0].MaterialId != 1) throw new Exception("Material redo mismatch.");
            doc.Undo();
            try { doc.AssignMaterial(0, 2); throw new Exception("Invalid material accepted."); }
            catch (ArgumentOutOfRangeException) { }
            try { doc.TransformUV(0, null, Matrix3x2.CreateScale(float.NaN)); throw new Exception("Invalid UV accepted."); }
            catch (ArgumentOutOfRangeException) { }
            Console.WriteLine($"Verified material, UV selection, clipboard and undo on MDX {revision}.");
            doc.CopyVertices(0, [0,1,4]);
            doc.DeleteVertices(0, [4]);
            var deleted = Parse(doc.ExportGeometry());
            if (deleted[0].Positions.Length != 5 || deleted[0].Indices.Length != 12 ||
                deleted[0].UV.Span[4] != source.UV.Span[5]) throw new Exception("Delete failed.");
            int[] pasted = doc.PasteVertices(0);
            doc.MoveVertices(0, pasted, Vector3.UnitZ);
            var exported = doc.ExportGeometry();
            var mesh = Parse(exported)[0];
            if (mesh.Positions.Length != 8 || mesh.Indices.Length != 15 || mesh.UV.Span[7] != source.UV.Span[4] ||
                mesh.Positions.Span[7] != source.Positions.Span[4] + Vector3.UnitZ ||
                mesh.Deform(7, default, pose) != source.Deform(4, default, pose) || exported[^1] != 42)
                throw new Exception("Paste, attributes or move failed.");
            doc.Undo(); doc.Undo(); doc.Undo();
            if (doc.HasEdits || !doc.ExportGeometry().SequenceEqual(vertexData)) throw new Exception("Topology undo failed.");
            doc.Redo(); doc.Redo(); doc.Redo();
            if (!doc.ExportGeometry().SequenceEqual(exported)) throw new Exception("Topology redo failed.");
            doc.DeleteVertices(0, Enumerable.Range(0,8), cut: true);
            if (Parse(doc.ExportGeometry())[0].Positions.Length != 0) throw new Exception("Cut failed.");
            doc.PasteVertices(0);
            if (!doc.ExportGeometry().SequenceEqual(exported)) throw new Exception("Cut and paste failed.");
        }
        Console.WriteLine("Vertex cut, copy, paste, delete, move, history and MDX roundtrip passed.");
        TransformChecks.Run();
        RigEditingChecks.Run(Fixture(800), 1);
        RigEditingChecks.Run(Fixture(1100, skin: true), 3);
        RigEditingChecks.Run(Fixture(1800, skin: true), 302);
        SkeletonChecks.Run();
        KeyChecks.Run();
        ClipChecks.Run();
        ParticleChecks.Run();
        RibbonChecks.Run();
        DiagnosticsChecks.Run();
        PrimitiveChecks.Run(Fixture(1800, skin: true));
        IslandChecks.Cube();
        SelectionChecks.Run();
        TopologyChecks.Run(StarterModel.Cube());
        TopologyChecks.Run(Fixture(1100, skin: true));
        TopologyChecks.Run(Fixture(1800, skin: true));
        var receiver=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        var part=new ModelDocument(new MemoryStream(Fixture(800)));
        var hand=receiver.Motion.Nodes.First(n=>!n.Helper);
        int weapon=receiver.PasteComponent(part.CopyMesh(0),hand.Id);
        if (Vector3.Distance(receiver.Position(weapon),hand.Pivot)>.001f ||
            Parse(receiver.ExportGeometry())[weapon].Weight(0,hand.Id)!=1) throw new Exception("Attachment binding");
        FbxChecks.Run();
        LayerChecks.Run();
        FbxChecks.Skin(Fixture(1100,skin:true),1);
        FbxChecks.Skin(Fixture(1800,skin:true),301);
        TextureChecks();
        PackChecks.Run(Fixture(800));
        using var classic = new MemoryStream(Fixture(800, teamBase: true));
        var layered = ModelAssets.Read(classic, MdxIndex.Read(classic));
        if (layered.Uses.Count != 3 || layered.PreviewTextureId(0) != 0 ||
            layered.PreviewTextureId(1) != 1 || layered.PreviewTextureId(2) != -1 ||
            !layered.IsPreviewTexture(0) || layered.Uses[0].Texture != 1)
            throw new Exception("Classic team base obscures diffuse bitmap.");
        var missingBase = Fixture(800, teamBase: true);
        int firstLayer = missingBase.AsSpan().IndexOf("LAYS"u8) + 8;
        BinaryPrimitives.WriteInt32LittleEndian(missingBase.AsSpan(firstLayer + 12), -1);
        using var fallback = new MemoryStream(missingBase);
        var alternate = ModelAssets.Read(fallback, MdxIndex.Read(fallback));
        if (alternate.PreviewTextureId(0) != 0 || !alternate.IsOpaque(0))
            throw new Exception("Missing base layer hid a usable opaque bitmap.");
        foreach (uint version in new uint[] { 800, 900, 1000, 1100, 1200, 1400, 1800 })
        {
            CheckEdits(version);
            LayerChecks.Team(new ModelDocument(new MemoryStream(Fixture(version))));
            var draft=new ModelDocument(new MemoryStream(Fixture(version)));
            var beforeLayers=draft.ExportGeometry();
            var newId=draft.CreateMaterial(0,[new(new(0,@"Textures\Weapon.blp",3),LayerFilter.Blend,17,.4f),
                new(new(1,"",0),LayerFilter.Additive)]);
            var afterLayers=draft.ExportGeometry();
            var reopened=new ModelDocument(new MemoryStream(afterLayers));
            var layers=reopened.ReadLayers(newId);
            if (layers.Length!=2 || layers[0].Texture!=new TextureEntry(0,@"Textures\Weapon.blp",3) ||
                layers[0].Shading!=17 || layers[0].Opacity!=.4f || layers[0].Filter!=LayerFilter.Blend ||
                layers[1].Texture.ReplaceableId!=1 || layers[1].Filter!=LayerFilter.Additive ||
                reopened.Meshes[1].MaterialId!=1 || reopened.Meshes[0].MaterialId!=newId)
                throw new Exception($"Layer copy failed for {version}");
            draft.Undo();
            if (!beforeLayers.SequenceEqual(draft.ExportGeometry())) throw new Exception("Layer undo");
            draft.Redo();
            if (!afterLayers.SequenceEqual(draft.ExportGeometry())) throw new Exception("Layer redo");
            try { draft.CreateMaterial(0,[new(new(0,"../escape",0))]); throw new Exception("Unsafe path accepted"); }
            catch (InvalidDataException) { }
            var original=Fixture(version,teamBase:version==800,hdMaps:version>=1100);
            var to=new ModelDocument(new MemoryStream(original));
            var from=new ModelDocument(new MemoryStream(original));
            int added=to.PasteComponent(from.CopyMesh(0));
            byte[] transferred=to.ExportGeometry();
            using var stream=new MemoryStream(transferred);
            var links=ModelAssets.Read(stream,MdxIndex.Read(stream));
            if (links.Warning!=null || links.MaterialCount!=3 || links.PreviewTextureId(2)<2 ||
                links.Textures.Count!=(version is 900 or 1000 ? 3 : 4) || Parse(transferred)[added].MaterialId!=2)
                throw new Exception($"Material remap failed for {version}");
            to.Undo();
            if (!original.SequenceEqual(to.ExportGeometry()) || to.HasEdits) throw new Exception("Component undo");
            to.Redo();
            if (!transferred.SequenceEqual(to.ExportGeometry())) throw new Exception("Component redo");
            from.PasteComponent(to.CopyMesh(added));
            if (!transferred.SequenceEqual(from.ExportGeometry())) throw new Exception("Component recopy");
            using var sample = new MemoryStream(Fixture(version));
            var assets = ModelAssets.Read(sample, MdxIndex.Read(sample));
            if (assets.Warning != null || assets.Textures.Count != 2 || assets.MaterialCount != 2 ||
                assets.Textures[0].Path != @"Textures\Crystal.blp" || assets.Textures[1].Name != "Team color" ||
                assets.Uses.Count != 2 || assets.Uses[1] != new TextureUse(1, 0, 1, 0))
                throw new Exception($"Incorrect texture links for {version}.");
            var meshes = Parse(Fixture(version));
            if (meshes.Count != (version == 800 ? 2 : 3) || meshes[0].Indices.Length != 24 || meshes[0].UV.Span[4] != new Vector2(.5f, 0) ||
                meshes[1].Positions.Length != 6 || meshes[1].Positions.Span[0].X != 2.3f ||
                meshes[1].MaterialId != 1 || meshes[^1].LevelOfDetail != (version == 800 ? -1 : 1))
                throw new Exception($"Incorrect mesh for {version}.");
        }

        foreach (uint revision in new uint[] { 1100,1800 })
        {
            using var hd = new MemoryStream(Fixture(revision,hdMaps:true));
            var maps = ModelAssets.Read(hd,MdxIndex.Read(hd));
            if (maps.MapId(0,0)!=0 || maps.MapId(0,1)!=1 || maps.MapId(0,2)!=1 ||
                maps.MapId(0,3)!=1 || maps.MapId(1,1)!=0 || maps.MapId(0,4)!=-1 ||
                !maps.PreviewIds.SequenceEqual(new[]{0,1})) throw new Exception("HD material slot mismatch.");
        }
        // Old HD shaders use one map per layer. Classic materials with the
        // same record layout must keep their original layer selection.
        var legacy = Fixture(1000,teamBase:true);
        int mtls = legacy.AsSpan().IndexOf("MTLS"u8);
        "Shader_HD_DefaultUnit"u8.CopyTo(legacy.AsSpan(mtls+20));
        using var oldHd = new MemoryStream(legacy);
        var stacked = ModelAssets.Read(oldHd,MdxIndex.Read(oldHd));
        if (stacked.MapId(0,0) != 1 || stacked.MapId(0,1) != 0 || stacked.PreviewSlot(stacked.Uses[1]) != 1)
            throw new Exception("Legacy HD layer indexing failed.");
        Console.WriteLine("Reforged normal, ORM and emission slot checks passed.");
        byte[] data = Fixture(1100);
        void Reject(int position, uint value)
        {
            byte[] copy = (byte[])data.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(position), value);
            try { Parse(copy); }
            catch (InvalidDataException) { return; }
            throw new Exception($"Bad geometry accepted at {position}.");
        }
        Reject(data.AsSpan().IndexOf("UVBS"u8) + 4, 5);
        Reject(data.AsSpan().IndexOf("UVBS"u8) + 8, 0x7fc00000);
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
