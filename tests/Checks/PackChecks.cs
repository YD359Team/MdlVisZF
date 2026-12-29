using System.IO.Compression;
using MdlVisZF.Core;

internal static class PackChecks
{
    // Uniform 8x8 four-component JPEG with a split BLP header, BGRA = 30,60,200,255.
    private static readonly byte[] Blp = Convert.FromBase64String("""
        QkxQMQAAAAAAAAAACAAAAAgAAAAAAAAAAAAAAAQBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
        AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD+AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
        AAAAAAAAAAAAAAAAAAAAAAAAAAAAZAAAAP/Y/+4ADkFkb2JlAGQAAAAAAP/bAEMAAQEBAQEBAQEBAQEBAQEBAQEBAQ
        EBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAf/AABQIAAgACARDEQBNEQBZEQBLEQD/
        xAAfAAABBQEBAQEBAQAAAAAAAAAAAQIDBAUGBwgJCgv/xAC1EAACAQMDAgQDBQUEBAAAAX0BAgMABBEFEiExQQYTUW
        EHInEUMoGRoQgjQrHBFVLR8CQzYnKCCQoWFxgZGiUmJygpKjQ1Njc4OTpDREVGR0hJSlNUVVZXWFlaY2RlZmdoaWpz
        dHV2d3h5eoOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4eLj5OXm5+
        jp6vHy8/T19vf4+fr/2gAOBEMATQBZAEsAAD8A/jvr+d+v6QK/v4r/2Q==
        """);

    private static TexturePack Pack(params string[] names)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
            foreach (string name in names)
            {
                using var file = zip.CreateEntry(name).Open();
                var image=PreviewTexture.Read(new MemoryStream(Blp));
                file.Write(Path.GetExtension(name) switch { ".png"=>image.ToPng(), ".tga"=>image.ToTga(), _=>Blp });
            }
        memory.Position = 0;
        return TexturePack.Read(memory);
    }

    public static void Run(byte[] fixture)
    {
        using var model = new MemoryStream(fixture);
        var assets = ModelAssets.Read(model, MdxIndex.Read(model));
        GameFolderChecks.Run(assets, Blp);
        var images = new Dictionary<int, PreviewTexture>();
        foreach (var name in new[] { @"Units\Creeps\GolemStatue\GolemStatue_Diffuse.tif", "Textures/Portrait_BG_Diffuse.TIFF" })
        {
            string stem = name.Replace('\\','/')[..name.LastIndexOf('.')];
            if (!TexturePack.Candidates(name).SequenceEqual(new[] { stem + ".dds", stem + ".blp" }))
                throw new Exception("TIF alias failed.");
        }
        if (TexturePack.Candidates("../escape.tif").Any() || TexturePack.Candidates(@"C:\bad.tif").Any())
            throw new Exception("Unsafe TIF reference.");
        var alias = fixture.ToArray();
        int pathStart = alias.AsSpan().IndexOf("Textures\\Crystal.blp"u8);
        "Textures\\Crystal.tif"u8.CopyTo(alias.AsSpan(pathStart));
        using var viaTif = new MemoryStream(alias);
        var refAssets = ModelAssets.Read(viaTif, MdxIndex.Read(viaTif));
        if (Pack("Textures/Crystal.dds").Apply(refAssets, new()) != (1,1,0) ||
            Pack("Textures/Crystal.blp").Apply(refAssets, new()) != (1,1,0))
            throw new Exception("TIF pack alias failed.");
        foreach (string ext in new[]{".png",".tga"})
            if (Pack("textures/Crystal"+ext).Apply(assets,new())!=(1,1,0))
                throw new Exception("Local art pack fallback failed.");
        var pack = Pack("textures/CRYSTAL.blp");
        if (pack.Apply(assets, images) != (1,1,0) || pack.Apply(assets, images) != (0,0,0))
            throw new Exception("Pack resolution or manual precedence failed.");
        var pixels = images[0].Pixels.Span;
        if (pixels[0] != 200 || pixels[1] != 60 || pixels[2] != 30 || pixels[3] != 255)
            throw new Exception($"JPEG channel mismatch: {pixels[0]} {pixels[1]} {pixels[2]} {pixels[3]}");
        if (Pack("Elsewhere/Crystal.blp").Apply(assets, new()) != (0,1,0))
            throw new Exception("Unexpected basename match.");
        if (!TexturePack.Candidates(@"Textures\Test.blp").SequenceEqual(new[]{"Textures/Test.blp","Textures/Test.dds"}))
            throw new Exception("Extension fallback failed.");
        foreach (var path in new[] { "../a.blp", "C:/a.dds", "/foo.dds", "a/../b.blp", "a//b.blp" })
            if (TexturePack.Key(path) != null) throw new Exception("Unsafe pack path.");
        try { Pack("a.blp", "A.BLP"); throw new Exception("Ambiguous pack accepted."); }
        catch (InvalidDataException) { }
        try { PreviewTexture.Read(new MemoryStream(Blp[..^1])); throw new Exception("Short mip accepted."); }
        catch (InvalidDataException) { }
        Console.WriteLine("Texture pack and BLP JPEG checks passed.");
    }
}
